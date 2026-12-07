package app.noir.mobile;
import java.io.*;
import java.net.*;
import java.util.*;
import java.util.concurrent.*;

// VLC connects only to this loopback bridge. For a PC library item the bridge pins the PC's HTTPS certificate and
// adds the paired device token; neither is exposed in VLC URLs or sent over cleartext Wi-Fi.
//
// A TV also plays internet stream links through it. VLC closes a secure connection by reading everything the server
// still sends, and it closes one on every jump in the file (the first is to the index at the end, before any picture).
// A TV decrypts slower than its network delivers, so that close never finished and no stream started. Here the bridge
// holds the secure connection and drops it at once; VLC only ever closes a plain local socket.
final class MediaProxy implements AutoCloseable {
    final ServerSocket server;final DataStore data;final String id,remote,key=UUID.randomUUID().toString();
    final ExecutorService pool=Executors.newFixedThreadPool(4);final Set<Socket> sockets=ConcurrentHashMap.newKeySet();final Set<HttpURLConnection> upstreams=ConcurrentHashMap.newKeySet();volatile boolean closed=false;
    // Where the stream link's redirects ended. Later requests go straight there instead of through every hop again.
    volatile String resolved;
    // The server has started sending the file: the link works, however long the player then takes to show a picture.
    volatile boolean answered;
    MediaProxy(DataStore data,String id)throws IOException{this(data,id,null);}
    /** Bridges an internet stream link instead of a PC library item. */
    MediaProxy(String remote)throws IOException{this(null,null,remote);}
    private MediaProxy(DataStore data,String id,String remote)throws IOException{this.data=data;this.id=id;this.remote=remote;server=new ServerSocket(0,8,InetAddress.getByName("127.0.0.1"));Thread accept=new Thread(()->{while(!closed)try{Socket s=server.accept();s.setSoTimeout(10000);sockets.add(s);pool.execute(()->serve(s));}catch(Exception e){if(closed)break;}},"Noir media bridge");accept.setDaemon(true);accept.start();}
    String url(){return "http://127.0.0.1:"+server.getLocalPort()+"/"+key;}
    void serve(Socket socket){HttpURLConnection upstream=null;try(socket){BufferedReader input=new BufferedReader(new InputStreamReader(socket.getInputStream(),java.nio.charset.StandardCharsets.US_ASCII));String first=input.readLine();if(first==null)return;String[] request=first.split(" ");OutputStream out=socket.getOutputStream();if(request.length!=3||!request[1].equals("/"+key)||!request[0].matches("GET|HEAD")){out.write("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n".getBytes());return;}String range=null,agent=null,referrer=null,line;int lines=0;while((line=input.readLine())!=null&&!line.isEmpty()){if(++lines>50||line.length()>4096)throw new IOException();String lower=line.toLowerCase(Locale.ROOT);if(lower.startsWith("range:")){String candidate=line.substring(6).trim();if(candidate.matches("bytes=(?:[0-9]+-[0-9]*|-[0-9]+)"))range=candidate;}else if(lower.startsWith("user-agent:"))agent=line.substring(11).trim();else if(lower.startsWith("referer:"))referrer=line.substring(8).trim();}
        if(remote==null){upstream=data.media(id,range);upstream.setRequestMethod(request[0]);}else upstream=openRemote(request[0],range,agent,referrer,out);if(upstream==null)return;upstreams.add(upstream);
        int code=upstream.getResponseCode();if(code==200||code==206)answered=true;String type=remote==null?null:upstream.getContentType();if(type==null||!type.matches("[\\w.+-]+/[\\w.+-]+"))type="application/octet-stream";
        StringBuilder headers=new StringBuilder("HTTP/1.1 "+code+" "+(code==206?"Partial Content":code==200?"OK":"Unavailable")+"\r\nConnection: close\r\nContent-Type: "+type+"\r\n");for(String h:new String[]{"Content-Length","Content-Range","Accept-Ranges"}){String value=upstream.getHeaderField(h);if(value!=null&&!value.contains("\r")&&!value.contains("\n"))headers.append(h).append(": ").append(value).append("\r\n");}headers.append("\r\n");out.write(headers.toString().getBytes(java.nio.charset.StandardCharsets.US_ASCII));out.flush();if(request[0].equals("GET")&&(code==200||code==206)){try(InputStream in=upstream.getInputStream()){byte[] b=new byte[65536];int n;while(!closed&&(n=in.read(b))!=-1)out.write(b,0,n);}}out.flush();
    }catch(Exception ignored){}finally{if(upstream!=null){upstreams.remove(upstream);upstream.disconnect();}sockets.remove(socket);}}
    /**
     * Opens the stream link, following its redirects here so the address they end at can be reused. Returns null when
     * VLC was sent to the address itself instead: a plain-http hop (this app sends no cleartext, and VLC closes a plain
     * connection without trouble) or a playlist (its relative addresses only resolve against the real one).
     */
    HttpURLConnection openRemote(String method,String range,String agent,String referrer,OutputStream out)throws IOException{
        String direct=resolved,address=direct!=null?direct:remote;
        for(int hop=0;hop<8;hop++){
            if(address.contains("\r")||address.contains("\n"))throw new IOException();
            if(!address.startsWith("https://")){if(!address.startsWith("http://"))throw new IOException();elsewhere(out,address);return null;}
            HttpURLConnection c=(HttpURLConnection)new URL(address).openConnection();c.setInstanceFollowRedirects(false);c.setConnectTimeout(10000);c.setReadTimeout(20000);c.setRequestMethod(method);
            // Asked for as it is stored: a compressed answer would lose its length, and VLC needs the length to seek.
            c.setRequestProperty("Accept-Encoding","identity");if(range!=null)c.setRequestProperty("Range",range);if(agent!=null)c.setRequestProperty("User-Agent",agent);if(referrer!=null)c.setRequestProperty("Referer",referrer);
            int code=c.getResponseCode();String location=c.getHeaderField("Location");
            if(code>=301&&code<=308&&code!=304&&location!=null){c.disconnect();address=new URL(new URL(address),location).toString();continue;}
            // A reused address that stopped working (its token ran out): ask the stream link again, once.
            if(code>=400&&code!=416&&direct!=null){c.disconnect();resolved=null;direct=null;address=remote;continue;}
            if(code<400)resolved=address;
            String type=String.valueOf(c.getContentType()).toLowerCase(Locale.ROOT),path=String.valueOf(new URL(address).getPath()).toLowerCase(Locale.ROOT);
            if(type.contains("mpegurl")||type.contains("dash+xml")||path.endsWith(".m3u8")||path.endsWith(".m3u")||path.endsWith(".mpd")){c.disconnect();elsewhere(out,address);return null;}
            return c;
        }
        throw new IOException("Too many redirects");
    }
    static void elsewhere(OutputStream out,String address)throws IOException{out.write(("HTTP/1.1 302 Found\r\nLocation: "+address+"\r\nContent-Length: 0\r\nConnection: close\r\n\r\n").getBytes(java.nio.charset.StandardCharsets.US_ASCII));out.flush();}
    public void close(){closed=true;try{server.close();}catch(Exception ignored){}for(Socket s:sockets)try{s.close();}catch(Exception ignored){}for(HttpURLConnection c:upstreams)try{c.disconnect();}catch(Exception ignored){}pool.shutdownNow();}
}
