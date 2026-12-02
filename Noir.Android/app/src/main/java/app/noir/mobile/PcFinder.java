package app.noir.mobile;
import android.os.Looper;
import android.os.SystemClock;
import java.io.IOException;
import java.io.InterruptedIOException;
import java.net.*;
import java.util.*;
import java.util.concurrent.*;
import java.util.concurrent.atomic.AtomicInteger;
import java.util.concurrent.atomic.AtomicReference;
import javax.net.ssl.HttpsURLConnection;
import javax.net.ssl.SSLException;

/** Finds the paired PC again when its address changed (new router, new DHCP lease). Only a host that passes the stored certificate pin counts; nothing secret is sent while looking. One scan at a time, and after a miss no new scan for a minute. */
final class PcFinder {
    static final long COOLDOWN_MS=60000,SCAN_MS=4500,TRUST_MS=15000;
    static final int THREADS=40,SCAN_CONNECT_MS=300,STORED_CONNECT_MS=1000;
    final DataStore data;
    volatile int scans;volatile long lastScanMs=-1;
    private boolean missed;private int misses;private List<String> missedOwn;private long missedAt;private volatile long reachedAt=-TRUST_MS;
    static long cooldown(int misses){return misses<=1?COOLDOWN_MS:misses==2?5*COOLDOWN_MS:30*COOLDOWN_MS;}
    /** Only Wi-Fi, hotspot and Ethernet interfaces: a mobile-data interface can carry a private 10.x address too, and the carrier's network must never be swept. */
    static boolean localInterface(String name){return name!=null&&(name.startsWith("wlan")||name.startsWith("swlan")||name.startsWith("eth")||name.startsWith("ap")||name.startsWith("softap"));}
    PcFinder(DataStore data){this.data=data;}
    /** True when the failure means nothing answered at the stored address (not an HTTP error, a pin mismatch or a read timeout). */
    static boolean unreachable(Throwable e){
        for(Throwable t=e;t!=null;t=t.getCause()){
            if(t instanceof SSLException||t instanceof DataStore.HttpStatus)return false;
            if(t instanceof ConnectException||t instanceof NoRouteToHostException||t instanceof UnknownHostException||t instanceof PortUnreachableException)return true;
            if(t instanceof SocketTimeoutException){String m=String.valueOf(t.getMessage());return m.contains("failed to connect")||m.contains("connect timed out");}
            if(t instanceof InterruptedIOException||t.getCause()==t)return false;
        }
        return false;
    }
    void reached(){reachedAt=SystemClock.elapsedRealtime();}
    /** For requests that connect later than they are built (streams, artwork, subtitles): a quick look at the stored address, and a rediscovery when it is gone. */
    void check(){
        if(data.fetchOverride!=null||onMain()||SystemClock.elapsedRealtime()-reachedAt<TRUST_MS)return;
        String addr=data.address();int colon=addr.lastIndexOf(':');if(colon<0)return;
        try{if(reach(addr.substring(0,colon),Integer.parseInt(addr.substring(colon+1)),STORED_CONNECT_MS)){reached();return;}}catch(NumberFormatException e){return;}
        recover(addr,data.pin());
    }
    /** After a request to failedAddr found nothing there: looks for the PC, saves its new address and returns true when a retry is worthwhile. */
    boolean recover(String failedAddr,String pin){
        if(data.fetchOverride!=null||onMain()||failedAddr.isEmpty())return false;
        synchronized(this){
            String now=data.address();if(!now.equals(failedAddr))return !now.isEmpty();
            if(data.adoptPeerAddress(failedAddr,pin))return true;
            int colon=failedAddr.lastIndexOf(':');String host=failedAddr.substring(0,colon);if(host.startsWith("127."))return false;
            List<String> own=localHosts();if(own.isEmpty())return false;
            // The wait grows with each miss on the same network (1 min, 5 min, then 30 min), so a PC that is off, or a network that is not home, is not swept over and over. A different network starts fresh.
            if(missed&&own.equals(missedOwn)&&SystemClock.elapsedRealtime()-missedAt<cooldown(misses))return false;
            if(!own.equals(missedOwn))misses=0;
            long started=SystemClock.elapsedRealtime();scans++;String hit;
            try{hit=probeAll(candidates(host,own),Integer.parseInt(failedAddr.substring(colon+1)),pin);}finally{lastScanMs=SystemClock.elapsedRealtime()-started;}
            if(hit==null){missed=true;misses++;missedOwn=own;missedAt=SystemClock.elapsedRealtime();return false;}
            missed=false;misses=0;missedOwn=null;reached();return hit.equals(host)||data.moveTo(failedAddr,pin,hit+failedAddr.substring(colon));
        }
    }
    static boolean onMain(){return Looper.myLooper()==Looper.getMainLooper();}
    /** This device's own private IPv4 addresses on interfaces that are up (never loopback). */
    static List<String> localHosts(){
        List<String> out=new ArrayList<>();
        try{Enumeration<NetworkInterface> all=NetworkInterface.getNetworkInterfaces();while(all!=null&&all.hasMoreElements()){NetworkInterface n=all.nextElement();if(!n.isUp()||n.isLoopback()||!localInterface(n.getName()))continue;for(InetAddress a:Collections.list(n.getInetAddresses()))if(a instanceof Inet4Address&&a.isSiteLocalAddress()&&!out.contains(a.getHostAddress()))out.add(a.getHostAddress());}}catch(SocketException ignored){}
        return out;
    }
    static boolean isPrivate(String host){
        String[] p=host.split("\\.");if(p.length!=4)return false;
        try{int a=Integer.parseInt(p[0]),b=Integer.parseInt(p[1]);return a==10||a==192&&b==168||a==172&&b>=16&&b<=31;}catch(NumberFormatException e){return false;}
    }
    /** The stored host first (when private), then every other host in each of this device's /24 networks. */
    static List<String> candidates(String storedHost,List<String> own){
        LinkedHashSet<String> out=new LinkedHashSet<>();if(isPrivate(storedHost))out.add(storedHost);
        for(String ip:own){String prefix=ip.substring(0,ip.lastIndexOf('.')+1);for(int n=1;n<=254;n++)if(!own.contains(prefix+n))out.add(prefix+n);}
        return new ArrayList<>(out);
    }
    static boolean reach(String host,int port,int timeoutMs){try(Socket s=new Socket()){s.connect(new InetSocketAddress(host,port),timeoutMs);return true;}catch(IOException e){return false;}}
    /** A real TLS request through the app's pinned path, without the token: any HTTP answer means the handshake passed the pin check. */
    static boolean verify(String addr,String pin){
        HttpsURLConnection c=null;
        try{c=DataStore.open(addr,pin,"","/v1/changes");c.setConnectTimeout(1500);c.setReadTimeout(2000);c.getResponseCode();return true;}catch(Exception e){return false;}finally{if(c!=null)c.disconnect();}
    }
    /** Probes the hosts in parallel (TCP connect, then the pin check on those that answer) and returns the first verified host, or null. Bounded by SCAN_MS. */
    static String probeAll(List<String> hosts,int port,String pin){
        if(hosts.isEmpty())return null;
        ThreadPoolExecutor pool=new ThreadPoolExecutor(THREADS,THREADS,1,TimeUnit.SECONDS,new LinkedBlockingQueue<>(),r->{Thread t=new Thread(r,"noir-pc-finder");t.setDaemon(true);return t;});
        CountDownLatch done=new CountDownLatch(1);AtomicReference<String> hit=new AtomicReference<>();AtomicInteger left=new AtomicInteger(hosts.size());
        try{
            for(String h:hosts)pool.execute(()->{try{if(hit.get()==null&&reach(h,port,SCAN_CONNECT_MS)&&verify(h+":"+port,pin)&&hit.compareAndSet(null,h))done.countDown();}finally{if(left.decrementAndGet()==0)done.countDown();}});
            try{done.await(SCAN_MS,TimeUnit.MILLISECONDS);}catch(InterruptedException e){Thread.currentThread().interrupt();}
        }finally{pool.shutdownNow();}
        return hit.get();
    }
}
