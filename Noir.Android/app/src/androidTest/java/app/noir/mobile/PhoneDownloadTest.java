package app.noir.mobile;

import android.content.*;
import androidx.test.platform.app.InstrumentationRegistry;
import org.json.*;
import org.junit.Test;
import static org.junit.Assert.*;
import java.io.*;
import java.net.*;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.*;
import java.util.concurrent.*;

/** Deterministic fixtures: no paired PC, internet service, or real account is used. */
public final class PhoneDownloadTest {
    JSONObject json(String value)throws Exception{return new JSONObject(value);}
    // Noir's own stream format carries no "ready" marker: a link in it is ready, as on the PC, unless it says it is still being fetched.
    @Test public void noirFormatLinksAreReady()throws Exception{
        JSONObject item=json("{imdb:'tt123',movie:true}"),settings=json("{preferredResolution:'1080p',language:'English'}");
        JSONObject response=json("{streams:[{name:'1080p',url:'https://cdn.invalid/a',description:'[NOIR_HASH:abc] [NOIR_SOURCE:Comet] [NOIR_AUDIO:English]'},{name:'⏳ 1080p',url:'https://cdn.invalid/b',description:'[NOIR_HASH:def] [NOIR_AUDIO:English]'},{name:'1080p',url:'https://cdn.invalid/c',description:'Another addon'}]}");
        List<JSONObject> choices=PhoneDownloadProvider.parse(response,item,settings);assertEquals(3,choices.size());assertTrue(choices.get(0).optBoolean("cached"));assertFalse(choices.get(1).optBoolean("cached"));assertFalse(choices.get(2).optBoolean("cached"));
    }
    @Test public void aioStreamsParsingAndChoice()throws Exception{
        JSONObject item=json("{imdb:'tt123',movie:false,season:2,episode:3}");JSONObject settings=json("{preferredResolution:'720p',language:'English',maxEpisodeBytes:2000,torBoxKey:'fixture-private'}");
        String hash="1234567890123456789012345678901234567890";
        JSONObject response=json("{streams:[{name:'1080p',url:'https://cdn.invalid/a',behaviorHints:{videoSize:1000},description:'[NOIR_AUDIO:English]'}, {infoHash:'"+hash+"',name:'Show 720p',url:'https://cdn.invalid/fixture-private',description:'[NOIR_AUDIO:English]',behaviorHints:{filename:'Show.S02E03.720p.mkv',videoSize:1500,proxyHeaders:{request:{'User-Agent':'fixture','Range':'forbidden'}}}}, {name:'Too large',url:'https://cdn.invalid/large',behaviorHints:{videoSize:3000}}, {externalUrl:'https://external.invalid/watch'}]}");
        List<JSONObject> choices=PhoneDownloadProvider.parse(response,item,settings);assertEquals(4,choices.size());List<JSONObject> ranked=PhoneDownloadProvider.ranked(choices,settings,"");assertEquals(2,ranked.size());assertEquals("720p",ranked.get(0).optString("resolution"));assertFalse(ranked.get(0).optJSONObject("headers").has("Range"));assertEquals("fixture",ranked.get(0).optJSONObject("headers").optString("User-Agent"));assertFalse(ranked.get(0).optString("name").contains("fixture-private"));
        assertEquals("https://aio.invalid/private/stream/series/tt123%3A2%3A3.json",PhoneDownloadProvider.streamUri("stremio://aio.invalid/private/manifest.json","tt123",false,2,3));
        assertEquals("https://aio.invalid/private/stream/movie/tt123.json?config=fixture",PhoneDownloadProvider.streamUri("https://aio.invalid/private/manifest.json?config=fixture","tt123",true,0,0));
        assertFalse(PhoneDownloadProvider.validUrl("file:///private"));assertFalse(PhoneDownloadProvider.validUrl("https://user:password@cdn.invalid/a"));assertArrayEquals(new int[]{2,3},PhoneDownloadProvider.episode("show.S02E03.mkv",1));
    }
    @Test public void seasonScopesAndStableIds()throws Exception{
        List<JSONObject> episodes=new ArrayList<>();for(int s=1;s<=2;s++)for(int e=1;e<=5;e++)episodes.add(json("{id:'"+s+"-"+e+"',season:"+s+",episode:"+e+",airsAt:'2020-01-01T00:00:00Z'}"));DataStore.put(episodes.get(0),"progress",json("{completed:true}"));DataStore.put(episodes.get(4),"airsAt","2099-01-01T00:00:00Z");Set<String> saved=Set.of("1-2");long now=System.currentTimeMillis();
        assertEquals(3,PhoneSeasonPlan.select(episodes,1,"Missing on phone","1",saved,now).size());assertEquals(2,PhoneSeasonPlan.select(episodes,1,"Unwatched","1",saved,now).size());assertEquals(2,PhoneSeasonPlan.select(episodes,1,"From episode N","3",saved,now).size());assertEquals("1-3",PhoneSeasonPlan.select(episodes,1,"Next N","1",saved,now).get(0).optString("id"));assertEquals(2,PhoneSeasonPlan.select(episodes,1,"Specific episodes","1,4",saved,now).size());assertEquals(8,PhoneSeasonPlan.select(episodes,1,"Several seasons","1-2",saved,now).size());
        assertEquals("episode-"+DiscoveryClient.hash("show:tt123:2:3"),PhoneSeasonPlan.episodeId("show:tt123",2,3));
        JSONObject title=json("{id:'tt123',name:'Fixture',noirType:'series',videos:[{season:1,episode:1,name:'First'},{season:1,episode:2,name:'Second'}]}");List<JSONObject> discovered=PhoneSeasonPlan.discoverItems(title);assertEquals("discover-series-tt123",discovered.get(0).optString("id"));assertEquals(PhoneSeasonPlan.episodeId("show:tt123",1,2),discovered.get(1).optString("id"));
    }
    Context isolated(){Context real=InstrumentationRegistry.getInstrumentation().getTargetContext();File root=new File(real.getFilesDir(),"phone-tests-"+UUID.randomUUID());root.mkdirs();return new ContextWrapper(real){@Override public Context getApplicationContext(){return this;}@Override public File getFilesDir(){return root;}@Override public File getExternalFilesDir(String type){File external=new File(root,"external");external.mkdirs();return external;}};}
    // Streams come from every source: this device's own link and the ones copied from the PC, asked together as Stremio asks its addons.
    @Test public void everyStreamSourceIsAskedAndJoined()throws Exception{
        JSONObject item=json("{imdb:'tt31867638',movie:false,season:2,episode:1}");
        JSONObject settings=json("{manifest:'https://aio.invalid/mine/manifest.json',streamLinks:['https://mf.invalid/cfg/manifest.json?x=1','https://AIO.invalid/mine/manifest.json/','https://down.invalid/manifest.json','https://bad.invalid/manifest.json']}");
        assertEquals(4,PhoneDownloadProvider.streamLinks(settings).size());assertEquals("https://aio.invalid/mine/manifest.json",PhoneDownloadProvider.streamLinks(settings).get(0));
        Set<String> asked=ConcurrentHashMap.newKeySet();
        PhoneDownloadProvider.Transport transport=(url,key,form,multipart)->{asked.add(url);String host=new URI(url).getHost();
            if(host.equals("aio.invalid"))return json("{streams:[{name:'[❌] torbox-search',description:'removed',streamData:{type:'error'}},{name:'[TB⏳] 1080p',url:'https://aio.invalid/play/1',behaviorHints:{filename:'Show.S02E01.1080p.mkv',videoSize:2000}}]}");
            if(host.equals("mf.invalid"))return json("{streams:[{name:'[TB⚡] MediaFusion 1080p',url:'https://mf.invalid/play/9',behaviorHints:{filename:'Show.S02E01.1080p.mkv',videoSize:2000}},{name:'Torrentio\\nTB error',title:'Invalid TorBox ApiKey/Token!',url:'https://mf.invalid/failed.mp4'},{name:'[❌] torbox',description:'Invalid API key.',url:'https://mf.invalid/placeholder'}]}");
            if(host.equals("bad.invalid"))return json("{error:{code:'BAD_TOKEN'}}");
            throw new IOException("down");};
        List<JSONObject> found=new PhoneDownloadProvider(settings,transport).searchStreams(item);
        assertEquals(4,asked.size());for(String url:asked)assertTrue(url,url.contains("/stream/series/tt31867638%3A2%3A1.json"));assertTrue(asked.contains("https://mf.invalid/cfg/stream/series/tt31867638%3A2%3A1.json?x=1"));
        assertEquals("The same release from two sources is listed once, ready copy first; a refused-key notice is not a stream",1,found.size());assertTrue(found.get(0).optBoolean("cached"));assertEquals("https://mf.invalid/play/9",found.get(0).optString("url"));
        assertEquals(1,PhoneStream.rank(found,"1080p",false).size());
        try{new PhoneDownloadProvider(json("{manifest:'https://down.invalid/manifest.json',streamLinks:['https://bad.invalid/manifest.json']}"),transport).searchStreams(item);fail("No source answered");}catch(IOException expected){}
        assertTrue(new PhoneDownloadProvider(json("{streamLinks:['https://aio.invalid/mine/manifest.json','https://bad.invalid/manifest.json']}"),transport).searchStreams(item).size()==1);
    }
    @Test public void copiedStreamSourcesStayEncryptedAndOnlyUsableOnesAreKept()throws Exception{
        Context context=isolated();PhoneDownloadSettings settings=new PhoneDownloadSettings(context);
        settings.save(json("{manifest:'https://aio.invalid/mine/manifest.json',streamLinks:['https://two.invalid/private-two/manifest.json','http://plain.invalid/manifest.json','https://aio.invalid/mine/manifest.json','not a link','https://TWO.invalid/private-two/manifest.json']}"));
        String disk=new String(Files.readAllBytes(new File(context.getFilesDir(),"phone-download-settings.enc").toPath()),StandardCharsets.UTF_8);assertFalse(disk.contains("private-two"));
        JSONObject loaded=new PhoneDownloadSettings(context).load();assertEquals(1,loaded.optJSONArray("streamLinks").length());assertEquals(2,PhoneDownloadProvider.streamLinks(loaded).size());
        assertFalse(PhoneDownloadSettings.safe("failed at https://two.invalid/private-two/manifest.json now",loaded).contains("private-two"));
        JSONObject fromOldPc=settings.imported(json("{manifest:'https://aio.invalid/mine/manifest.json'}"));settings.save(fromOldPc);assertEquals(1,PhoneDownloadProvider.streamLinks(new PhoneDownloadSettings(context).load()).size());
    }
    @Test public void encryptedSettingsAndSourcesSurviveReopen()throws Exception{
        Context context=isolated();PhoneDownloadSettings settings=new PhoneDownloadSettings(context);JSONObject config=json("{manifest:'https://aio.invalid/private-fixture/manifest.json',torBoxKey:'fixture-secret',realDebridKey:'fixture-rd'}");settings.save(config);String disk=new String(Files.readAllBytes(new File(context.getFilesDir(),"phone-download-settings.enc").toPath()),StandardCharsets.UTF_8);assertFalse(disk.contains("fixture-secret"));assertFalse(disk.contains("private-fixture"));assertEquals("fixture-secret",new PhoneDownloadSettings(context).load().optString("torBoxKey"));assertNotEquals(settings.seal("same"),settings.seal("same"));
    }
    @Test public void pcOffResumesWithRangeAndPlaysFromLocalRecord()throws Exception{transferFixture(false);}
    @Test public void changedEtagRestartsWithoutMixingBytes()throws Exception{transferFixture(true);}
    @Test public void nativeTorBoxPackNeedsNoPc()throws Exception{
        String hash="1234567890123456789012345678901234567890";List<String> calls=new ArrayList<>();
        JSONObject config=json("{torBoxKey:'fixture-key'}");PhoneDownloadProvider provider=new PhoneDownloadProvider(config,(url,key,form,multipart)->{
            assertEquals("fixture-key",key);calls.add(url);
            if(url.contains("checkcached"))return json("{success:true,data:[{hash:'"+hash+"',files:[{id:5,name:'Show.S02E03.mkv',size:200}]}]}");
            if(url.endsWith("mylist?bypass_cache=true"))return json("{success:true,data:[]}");
            if(url.endsWith("createtorrent")){assertTrue(multipart);assertEquals("magnet:?xt=urn:btih:"+hash,form.get("magnet"));return json("{success:true,data:{torrent_id:42}}");}
            if(url.contains("mylist?id=42"))return json("{success:true,data:[{hash:'"+hash+"',download_present:true,files:[{id:5,name:'Show.S02E03.mkv',size:200}]}]}");
            if(url.contains("requestdl")){assertTrue(url.contains("file_id=5"));return json("{success:true,data:'https://cdn.invalid/torbox'}");}throw new AssertionError("Unexpected TorBox operation");
        });
        JSONObject pack=json("{hash:'"+hash+"',service:'torbox',name:'Show 1080p',pack:true}");JSONObject item=json("{season:2,episode:3}");List<JSONObject> files=provider.files(pack,item);assertEquals(3,files.get(0).optInt("episode"));assertEquals("https://cdn.invalid/torbox",provider.resolve(files.get(0),item,()->false).optString("url"));assertTrue(calls.stream().anyMatch(s->s.contains("createtorrent")));
    }
    @Test public void nativeRealDebridSelectionMapsTheCorrectLink()throws Exception{
        String hash="1234567890123456789012345678901234567890";boolean[] selected={false};PhoneDownloadProvider provider=new PhoneDownloadProvider(json("{realDebridKey:'fixture-rd'}"),(url,key,form,multipart)->{
            assertEquals("fixture-rd",key);assertFalse(multipart);
            if(url.contains("torrents?"))return new JSONArray();
            if(url.endsWith("addMagnet")){assertEquals("magnet:?xt=urn:btih:"+hash,form.get("magnet"));return json("{id:'ABC'}");}
            if(url.endsWith("info/ABC"))return json("{hash:'"+hash+"',status:'"+(selected[0]?"downloaded":"waiting_files_selection")+"',files:[{id:1,path:'/Show.S02E02.mkv',bytes:100,selected:1},{id:7,path:'/Show.S02E03.mkv',bytes:200,selected:1}],links:['https://rd.invalid/first','https://rd.invalid/second']}");
            if(url.endsWith("selectFiles/ABC")){assertEquals("1,7",form.get("files"));selected[0]=true;return new JSONObject();}
            if(url.endsWith("unrestrict/link")){assertEquals("https://rd.invalid/second",form.get("link"));return json("{download:'https://cdn.invalid/rd'}");}throw new AssertionError("Unexpected RD operation");
        });
        JSONObject item=json("{season:2,episode:3}"),pack=json("{hash:'"+hash+"',service:'rd',pack:true}");List<JSONObject> files=provider.files(pack,item);assertEquals("https://cdn.invalid/rd",provider.resolve(files.get(1),item,()->false).optString("url"));assertTrue(selected[0]);
    }
    @Test public void expiredDirectLinkRepeatsEpisodeSearchWithoutPc()throws Exception{
        Context context=isolated();DataStore previous=NoirApp.data;DataStore data=new DataStore(context);NoirApp.data=data;ExecutorService server=Executors.newSingleThreadExecutor();
        try(ServerSocket socket=new ServerSocket(0,2,InetAddress.getByName("127.0.0.1"))){socket.setSoTimeout(15000);String base="http://127.0.0.1:"+socket.getLocalPort();boolean[] searched={false};
            Future<?> served=server.submit(()->{try{for(int n=0;n<2;n++)try(Socket client=socket.accept()){BufferedReader input=new BufferedReader(new InputStreamReader(client.getInputStream(),StandardCharsets.US_ASCII));String request=input.readLine();String line;while((line=input.readLine())!=null&&!line.isEmpty()){}OutputStream output=client.getOutputStream();if(n==0){assertTrue(request.contains("/expired"));output.write("HTTP/1.1 403 Forbidden\r\nContent-Length: 0\r\nConnection: close\r\n\r\n".getBytes(StandardCharsets.US_ASCII));}else{assertTrue(request.contains("/fresh"));output.write("HTTP/1.1 200 OK\r\nContent-Length: 4\r\nETag: \"new\"\r\nConnection: close\r\n\r\nDATA".getBytes(StandardCharsets.US_ASCII));}output.flush();}}catch(Exception e){throw new RuntimeException(e);}});
            PhoneDownloadSettings settings=new PhoneDownloadSettings(context);settings.save(json("{manifest:'https://aio.invalid/private/manifest.json'}"));DownloadStore store=new DownloadStore(context,c->new PhoneDownloadProvider(c,(url,key,form,multipart)->{assertEquals("https://aio.invalid/private/stream/series/tt987654%3A2%3A3.json",url);assertEquals("",key);searched[0]=true;return json("{streams:[{url:'"+base+"/fresh',behaviorHints:{filename:'Fixture.S02E03.mkv',videoSize:4}}]}");}));
            JSONObject item=json("{id:'discover-series-tt987654',title:'Fixture',group:'show:tt987654',imdb:'tt987654',season:2,episode:3}"),choice=json("{service:'direct',name:'Fixture.S02E03.mkv',url:'"+base+"/expired',size:4}");store.enqueuePhone(item,choice);store.transfer(item.optString("id"),j->{});served.get(15,TimeUnit.SECONDS);assertTrue(searched[0]);assertEquals("complete",store.job(item.optString("id")).optString("status"));assertEquals("DATA",new String(Files.readAllBytes(store.file(item.optString("id"),false).toPath()),StandardCharsets.US_ASCII));assertFalse(data.paired());
        }finally{NoirApp.data=previous;data.network.shutdownNow();data.images.shutdownNow();server.shutdownNow();}
    }
    @Test public void foregroundDownloadFinishesWithScreenOffAndPlaysOffline()throws Exception{
        Context context=isolated();DataStore previousData=NoirApp.data;DownloadStore previousDownloads=NoirApp.downloads;DataStore data=new DataStore(context);DownloadStore store=new DownloadStore(context);NoirApp.data=data;NoirApp.downloads=store;
        android.app.Instrumentation instrumentation=InstrumentationRegistry.getInstrumentation();ExecutorService server=Executors.newSingleThreadExecutor();CountDownLatch background=new CountDownLatch(1);DownloadsActivity[] screen={null};PlayerActivity[] player={null};
        try(ServerSocket socket=new ServerSocket(0,1,InetAddress.getByName("127.0.0.1"))){socket.setSoTimeout(20000);byte[] video;try(InputStream input=instrumentation.getContext().getAssets().open("phone-offline-fixture.mkv")){video=DataStore.read(input,1024*1024);}
            Future<?> served=server.submit(()->{try(Socket client=socket.accept()){client.setSoTimeout(20000);BufferedReader input=new BufferedReader(new InputStreamReader(client.getInputStream(),StandardCharsets.US_ASCII));String line;while((line=input.readLine())!=null&&!line.isEmpty()){}if(!background.await(15,TimeUnit.SECONDS))throw new AssertionError("App never entered background");OutputStream output=client.getOutputStream();output.write(("HTTP/1.1 200 OK\r\nContent-Length: "+video.length+"\r\nETag: \"offline-video\"\r\nConnection: close\r\n\r\n").getBytes(StandardCharsets.US_ASCII));output.write(video);output.flush();}catch(Exception e){throw new RuntimeException(e);}});
            JSONObject item=json("{id:'discover-movie-tt987650',title:'Offline playback fixture',group:'movie:tt987650',imdb:'tt987650',movie:true}");JSONObject choice=json("{service:'direct',name:'Offline movie',url:'http://127.0.0.1:"+socket.getLocalPort()+"/movie',size:"+video.length+"}");store.enqueuePhone(item,choice);
            screen[0]=(DownloadsActivity)instrumentation.startActivitySync(new Intent(instrumentation.getTargetContext(),DownloadsActivity.class).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK));instrumentation.runOnMainSync(()->screen[0].startForegroundService(new Intent(screen[0],DownloadService.class)));
            instrumentation.getUiAutomation().executeShellCommand("input keyevent KEYCODE_HOME").close();instrumentation.getUiAutomation().executeShellCommand("input keyevent KEYCODE_SLEEP").close();Thread.sleep(700);assertFalse(instrumentation.getTargetContext().getSystemService(android.os.PowerManager.class).isInteractive());background.countDown();
            String id=item.optString("id");for(int n=0;n<100&&!store.job(id).optString("status").equals("complete");n++)Thread.sleep(100);served.get(15,TimeUnit.SECONDS);assertEquals(store.job(id).toString(),"complete",store.job(id).optString("status"));assertFalse(data.paired());assertArrayEquals(video,Files.readAllBytes(store.file(id,false).toPath()));
            instrumentation.getUiAutomation().executeShellCommand("input keyevent KEYCODE_WAKEUP").close();instrumentation.getUiAutomation().executeShellCommand("wm dismiss-keyguard").close();Thread.sleep(300);
            player[0]=(PlayerActivity)instrumentation.startActivitySync(new Intent(instrumentation.getTargetContext(),PlayerActivity.class).putExtra("id",id).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK));// The clip is 5 s: on a slow launch it can play to the end before the first poll. Ended (6) after starting is a successful play; a file that cannot open ends in Error (7).
            for(int n=0;n<150&&(player[0].player==null||!player[0].player.isPlaying()&&player[0].player.getPlayerState()!=6);n++)Thread.sleep(100);assertNotNull(player[0].player);assertTrue("Downloaded movie must play with no paired PC: "+player[0].message.getText()+" state="+player[0].player.getPlayerState(),player[0].player.isPlaying()||player[0].player.getPlayerState()==6);assertNull(player[0].proxy);
        }finally{background.countDown();instrumentation.getUiAutomation().executeShellCommand("input keyevent KEYCODE_WAKEUP").close();instrumentation.runOnMainSync(()->{if(player[0]!=null)player[0].finish();if(screen[0]!=null)screen[0].finish();instrumentation.getTargetContext().stopService(new Intent(instrumentation.getTargetContext(),DownloadService.class));});instrumentation.waitForIdleSync();if(player[0]!=null){for(int n=0;n<100;n++){boolean[] destroyed={false};instrumentation.runOnMainSync(()->destroyed[0]=player[0].destroyed);if(destroyed[0])break;Thread.sleep(50);}}NoirApp.data=previousData;NoirApp.downloads=previousDownloads;data.network.shutdownNow();data.images.shutdownNow();server.shutdownNow();}
    }
    void transferFixture(boolean restart)throws Exception{
        Context context=isolated();DataStore previousData=NoirApp.data;DownloadStore previousDownloads=NoirApp.downloads;DataStore data=new DataStore(context);DownloadStore store=new DownloadStore(context);NoirApp.data=data;NoirApp.downloads=store;assertFalse(data.paired());
        byte[] expected=new byte[65536];for(int n=0;n<expected.length;n++)expected[n]=(byte)(n%251);
        ExecutorService server=Executors.newSingleThreadExecutor();
        try(ServerSocket socket=new ServerSocket(0,1,InetAddress.getByName("127.0.0.1"))){socket.setSoTimeout(15000);Future<String> request=server.submit(()->{try(Socket client=socket.accept()){client.setSoTimeout(15000);BufferedReader input=new BufferedReader(new InputStreamReader(client.getInputStream(),StandardCharsets.US_ASCII));StringBuilder lines=new StringBuilder();String line;while((line=input.readLine())!=null&&!line.isEmpty())lines.append(line).append('\n');int start=restart?0:1024;OutputStream out=client.getOutputStream();out.write(((restart?"HTTP/1.1 200 OK\r\n":"HTTP/1.1 206 Partial Content\r\nContent-Range: bytes 1024-65535/65536\r\n")+"ETag: \""+(restart?"new":"fixture")+"\"\r\nContent-Length: "+(expected.length-start)+"\r\nConnection: close\r\n\r\n").getBytes(StandardCharsets.US_ASCII));out.write(expected,start,expected.length-start);out.flush();return lines.toString();}});
            JSONObject item=json("{id:'discover-movie-tt987654',title:'Standalone fixture',movie:true,imdb:'tt987654',group:'movie:tt987654'}");JSONObject choice=json("{service:'direct',name:'Fixture',size:65536,headers:{}} ");DataStore.put(choice,"url","http://127.0.0.1:"+socket.getLocalPort()+"/video?token=fixture-private-source");store.enqueuePhone(item,choice);String id=item.optString("id");try(FileOutputStream part=new FileOutputStream(store.file(id,true))){part.write(expected,0,1024);}store.update(id,"queued",1024,65536,"\"fixture\"","");
            String queue=new String(Files.readAllBytes(new File(context.getFilesDir(),"downloads.json").toPath()),StandardCharsets.UTF_8);assertFalse(queue.contains("fixture-private-source"));store=new DownloadStore(context);NoirApp.downloads=store;store.transfer(id,j->{});assertEquals(store.job(id).toString(),"complete",store.job(id).optString("status"));String headers=request.get(15,TimeUnit.SECONDS).toLowerCase(Locale.ROOT);assertTrue(headers.contains("range: bytes=1024-"));assertTrue(headers.contains("if-range: \"fixture\""));assertArrayEquals(expected,Files.readAllBytes(store.file(id,false).toPath()));assertTrue(data.localFile(id).startsWith("file:"));assertNotNull(new DataStore(context).item(id));
            String viewing=UUID.randomUUID().toString();data.progress(id,viewing,127.5,1800,false);DataStore reopened=new DataStore(context);assertEquals(127.5,reopened.item(id).getJSONObject("progress").getDouble("position"),.001);assertEquals(1,reopened.pendingCount("progress"));assertEquals("tt987654",reopened.items().getJSONObject(0).optString("imdb"));reopened.network.shutdownNow();reopened.images.shutdownNow();
        }finally{NoirApp.data=previousData;NoirApp.downloads=previousDownloads;data.network.shutdownNow();data.images.shutdownNow();server.shutdownNow();}
    }
}
