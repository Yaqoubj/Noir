package app.noir.mobile;
import org.junit.Test;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.util.*;
import static org.junit.Assert.*;

public final class SubtitleAddonTest {
 @Test public void normalizeSubtitleAddonLinks()throws Exception{
  String base="https://addon.example/private-token";
  for(String link:new String[]{base,base+"/",base+"/manifest.json","stremio://addon.example/private-token/manifest.json","https://ADDON.example:443/private-token/manifest.json"})assertEquals(base,SubtitleClient.normalizeAddon(link));
  assertEquals("",SubtitleClient.normalizeAddon(" "));
  for(String link:new String[]{"http://addon.example/manifest.json","https://addon.example:8443/manifest.json","https://user:secret@addon.example/manifest.json","https://addon.example/manifest.json?token=secret","https://addon.example/#fragment","https://localhost/manifest.json"})try{SubtitleClient.normalizeAddon(link);fail("Invalid source accepted");}catch(IOException expected){}
 }
 // With no key, both free sources are asked: the Stremio addon and the older OpenSubtitles search, which has Arabic the addon leaves out.
 @Test public void bothFreeSourcesAreAskedAndTheOlderOneAddsItsFiles()throws Exception{
  assertEquals("https://rest.opensubtitles.org/search/imdbid-0209144/sublanguageid-ara",SubtitleClient.olderUrl("tt0209144",true,0,0,"ar"));
  assertEquals("https://rest.opensubtitles.org/search/episode-2/imdbid-123/season-1/sublanguageid-eng",SubtitleClient.olderUrl("tt123",false,1,2,"en"));
  org.json.JSONObject item=new org.json.JSONObject().put("id","x").put("imdb","tt123").put("title","Show").put("season",1).put("episode",2);org.json.JSONArray rows=new org.json.JSONArray();
  String[][] all={{"few","5","2","srt","https://dl.opensubtitles.org/f/few.gz","0"},{"many","90","2","srt","https://dl.opensubtitles.org/f/many.gz","0"},{"other-episode","500","3","srt","https://dl.opensubtitles.org/f/o.gz","0"},{"not-text","500","2","sub","https://dl.opensubtitles.org/f/n.gz","0"},{"elsewhere","500","2","srt","https://elsewhere.example/x.gz","0"},{"plain","500","2","srt","http://dl.opensubtitles.org/p.gz","0"},{"bad","500","2","srt","https://dl.opensubtitles.org/f/b.gz","1"}};
  for(String[] r:all)rows.put(new org.json.JSONObject().put("IDSubtitleFile",r[0]).put("SubLanguageID","ara").put("SubDownloadsCnt",r[1]).put("SeriesSeason","1").put("SeriesEpisode",r[2]).put("SubFormat",r[3]).put("SubFileName","Show.S01E0"+r[2]+"."+r[3]).put("MovieReleaseName","Show.S01E0"+r[2]).put("SubDownloadLink",r[4]).put("SubBad",r[5]));
  byte[] older=rows.toString().getBytes(StandardCharsets.UTF_8);
  List<org.json.JSONObject> parsed=SubtitleClient.older(older,item,"ar","Show S01E02");assertEquals(2,parsed.size());assertEquals("many",parsed.get(0).optString("id"));assertEquals("few",parsed.get(1).optString("id"));assertTrue(SubtitleClient.older(older,item,"en","Show").isEmpty());
  String addon="{\"subtitles\":[{\"id\":\"a\",\"lang\":\"ara\",\"url\":\"https://subs.example/a.srt\"}]}";boolean[] addonDown={false};List<String> asked=Collections.synchronizedList(new ArrayList<>());
  SubtitleClient client=new SubtitleClient(null,item,(url,max)->{asked.add(url);if(url.startsWith("https://rest.opensubtitles.org/"))return older;if(addonDown[0])throw new IOException("down");return addon.getBytes(StandardCharsets.UTF_8);});
  List<org.json.JSONObject> found=client.defaultSearch("ar","tt123");assertEquals(3,found.size());assertEquals(2,asked.size());assertTrue(asked.contains("https://rest.opensubtitles.org/search/episode-2/imdbid-123/season-1/sublanguageid-ara"));
  addonDown[0]=true;found=client.defaultSearch("ar","tt123");assertEquals("The older search still answers when the Stremio addon is down",2,found.size());
 }
 @Test public void sourceSelectionAndSearchPathsArePure()throws Exception{
  String base="https://addon.example/private-token",defaultSource=SubtitleClient.DEFAULT_SOURCE;
  List<String> only=SubtitleClient.searchUrls(base+"/manifest.json",true,"tt123",false,1,2,"Show WEB.mkv","0123456789abcdef");assertEquals(1,only.size());assertEquals(base+"/subtitles/series/tt123%3A1%3A2/filename=Show%20WEB.mkv&videoHash=0123456789abcdef.json",only.get(0));
  List<String> mixed=SubtitleClient.searchUrls(base,false,"tt123",true,0,0,"Movie.mkv","");assertEquals(2,mixed.size());assertTrue(mixed.get(0).startsWith(base+"/subtitles/movie/tt123/"));assertTrue(mixed.get(1).startsWith(defaultSource+"/subtitles/movie/tt123/"));assertFalse(mixed.get(0).contains("videoHash"));
  for(boolean exclusive:new boolean[]{true,false}){List<String> defaults=SubtitleClient.searchUrls("",exclusive,"tt123",true,0,0,"Movie","");assertEquals(1,defaults.size());assertTrue(defaults.get(0).startsWith(defaultSource+"/"));}
  assertEquals(1,SubtitleClient.searchUrls(defaultSource,false,"tt123",true,0,0,"Movie","").size());
 }
 @Test public void manifestResourcesAndLanguageAliases()throws Exception{
  for(String resources:new String[]{"[\"subtitles\"]","[{\"name\":\"subtitles\"}]"})assertEquals("SubDL",SubtitleClient.manifestName(("{\"name\":\"SubDL\",\"resources\":"+resources+"}").getBytes(StandardCharsets.UTF_8)));
  try{SubtitleClient.manifestName("{\"resources\":[\"stream\"]}".getBytes(StandardCharsets.UTF_8));fail("Non-subtitle addon accepted");}catch(IOException expected){}
  for(String value:new String[]{"en","eng","English","ENGLISH"," English "})assertEquals("en",SubtitleClient.language(value));for(String value:new String[]{"ar","ara","Arabic","ARABIC"})assertEquals("ar",SubtitleClient.language(value));
 }
 @Test public void searchesUseThisPhonesEncryptedSourceSettings()throws Exception{
  android.content.Context real=androidx.test.platform.app.InstrumentationRegistry.getInstrumentation().getTargetContext();java.io.File root=new java.io.File(real.getFilesDir(),"subtitle-addon-test-"+UUID.randomUUID());assertTrue(root.mkdirs());
  android.content.Context context=new android.content.ContextWrapper(real){@Override public android.content.Context getApplicationContext(){return this;}@Override public java.io.File getFilesDir(){return root;}@Override public java.io.File getExternalFilesDir(String type){return root;}};
  DataStore data=new DataStore(context);PhoneDownloadSettings storage=new PhoneDownloadSettings(context);String base="https://addon.example/private-token";
  org.json.JSONObject config=new org.json.JSONObject().put("subtitleAddonUrl",base+"/manifest.json").put("subtitleAddonOnly",true);storage.save(config);assertEquals(base,new PhoneDownloadSettings(context).load().optString("subtitleAddonUrl"));assertFalse(new String(java.nio.file.Files.readAllBytes(new java.io.File(root,"phone-download-settings.enc").toPath()),StandardCharsets.UTF_8).contains("private-token"));
  List<String> requests=Collections.synchronizedList(new ArrayList<>());org.json.JSONObject item=new org.json.JSONObject().put("id","addon-test").put("imdb","tt123").put("movie",true);String older="https://rest.opensubtitles.org/";
  SubtitleClient client=new SubtitleClient(data,item,(url,limit)->{requests.add(url);boolean custom=url.startsWith(base);return ("{\"subtitles\":[{\"id\":\""+(custom?"custom":"default")+"\",\"lang\":\"English\",\"url\":\"https://subs.example/shared\"},{\"id\":\"unique\",\"lang\":\"en\",\"url\":\"https://subs.example/"+(custom?"custom":"default")+"\"}]}").getBytes(StandardCharsets.UTF_8);});client.identityRead=true;
  List<org.json.JSONObject> found=client.search("en");assertEquals(1,requests.size());assertTrue(requests.get(0).startsWith(base+"/"));assertEquals("custom",found.get(0).optString("id"));
  config.put("subtitleAddonOnly",false);storage.save(config);requests.clear();found=client.search("en");assertEquals("The default is only asked for what the chosen source lacks",1,requests.size());assertTrue(requests.get(0).startsWith(base+"/"));assertEquals(2,found.size());assertEquals("custom",found.get(0).optString("id"));
  requests.clear();try{client.search("ar");fail("Neither source has Arabic");}catch(IOException expected){/* The chosen addon first, then both free sources (the older search answers on its own thread). */assertEquals(3,requests.size());assertTrue(requests.get(0).startsWith(base+"/"));assertTrue(requests.stream().anyMatch(u->u.startsWith(SubtitleClient.DEFAULT_SOURCE+"/")));assertTrue(requests.stream().anyMatch(u->u.startsWith(older)));}
  storage.save(new org.json.JSONObject());requests.clear();client.search("en");assertEquals(2,requests.size());assertTrue(requests.stream().anyMatch(u->u.startsWith(SubtitleClient.DEFAULT_SOURCE+"/")));assertTrue(requests.stream().anyMatch(u->u.startsWith(older)));
 }

}
