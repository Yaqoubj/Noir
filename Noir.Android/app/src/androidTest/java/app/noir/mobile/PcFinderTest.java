package app.noir.mobile;

import android.net.Uri;
import org.junit.*;
import java.io.*;
import java.net.*;
import java.util.*;
import javax.net.ssl.SSLHandshakeException;
import static org.junit.Assert.*;

/** The PC moved to another address: the phone finds it again by the certificate pin, saves the new address and retries. Runs against the PC fixture (10.0.2.2 from the emulator). */
public final class PcFinderTest {
    DataStore data;String home,pin;int port;PcFinder original;
    @Before public void pair()throws Exception{
        String link=TestRunner.arguments.getString("pairUri");Uri uri=Uri.parse(link.trim());home=uri.getQueryParameter("address");port=Integer.parseInt(home.substring(home.lastIndexOf(':')+1));
        data=NoirApp.data;if(!data.paired())data.pair(link);else data.sync();assertTrue(data.paired());pin=data.pin();original=data.finder;
        data.moveTo(data.address(),pin,home);data.finder=new PcFinder(data);
    }
    @After public void restore(){data.finder=original;data.moveTo(data.address(),pin,home);data.flush();}

    @Test public void relocatedPcIsFoundAgainAndTheSyncSucceeds()throws Exception{
        assertTrue("fixture is reached at "+home,home.startsWith("10.0.2.2:"));
        assertTrue(data.moveTo(home,pin,"10.0.2.99:"+port));assertEquals("10.0.2.99:"+port,data.address());
        long started=System.nanoTime();data.sync();long ms=(System.nanoTime()-started)/1000000;
        assertEquals("saved the rediscovered address",home,data.address());assertEquals(1,data.finder.scans);assertEquals("Connected · synced",data.lastSyncState());
        android.util.Log.i("PcFinderTest","sync after address change: "+ms+" ms in total, scan "+data.finder.lastScanMs+" ms");
        data.sync();assertEquals("a later sync does not scan again",1,data.finder.scans);
    }
    @Test public void aHostThatAnswersButFailsThePinCheckIsNotAdopted()throws Exception{
        assertNull("right host, wrong pin",PcFinder.probeAll(Arrays.asList("10.0.2.2"),port,"0".repeat(64)));
        assertEquals("right host, right pin","10.0.2.2",PcFinder.probeAll(Arrays.asList("10.0.2.2"),port,pin));
        try(ServerSocket silent=new ServerSocket(0)){
            final List<Socket> held=Collections.synchronizedList(new ArrayList<>());final ByteArrayOutputStream received=new ByteArrayOutputStream();
            Thread accept=new Thread(()->{try{while(true){Socket s=silent.accept();held.add(s);new Thread(()->{try{byte[] b=new byte[4096];int n=s.getInputStream().read(b);if(n>0)synchronized(received){received.write(b,0,n);}}catch(IOException ignored){}}).start();}}catch(IOException ignored){}});accept.setDaemon(true);accept.start();
            long started=System.nanoTime();assertNull("accepts TCP, never speaks TLS",PcFinder.probeAll(Arrays.asList("127.0.0.1"),silent.getLocalPort(),pin));
            long ms=(System.nanoTime()-started)/1000000;assertTrue("bounded, took "+ms+" ms",ms<PcFinder.SCAN_MS+1000);
            assertFalse("it did get a connection",held.isEmpty());synchronized(received){assertFalse("the token or any HTTP header never reaches it",received.toString("ISO-8859-1").contains("Bearer")||received.toString("ISO-8859-1").contains("Authorization"));}
            for(Socket s:held)s.close();
        }
    }
    @Test public void aSecondFailedScanInsideTheCooldownDoesNotScanAgain()throws Exception{
        assertTrue(data.moveTo(home,pin,"10.0.2.99:22222"));
        try{data.sync();fail("nothing listens there");}catch(IOException e){assertEquals(Loc.t(DataStore.NO_PC),e.getMessage());}
        assertEquals(1,data.finder.scans);assertEquals("10.0.2.99:22222",data.address());assertEquals(Loc.t(DataStore.NO_PC),data.problemLine());
        long started=System.nanoTime();try{data.sync();fail("still nothing");}catch(IOException e){assertEquals(Loc.t(DataStore.NO_PC),e.getMessage());}
        assertEquals("cool-down: no second scan",1,data.finder.scans);assertEquals("10.0.2.99:22222",data.address());
        android.util.Log.i("PcFinderTest","second failing sync took "+(System.nanoTime()-started)/1000000+" ms, first scan "+data.finder.lastScanMs+" ms");
    }
    @Test public void candidatesAndFailureKinds(){
        List<String> list=PcFinder.candidates("10.0.2.99",Arrays.asList("10.0.2.15"));
        assertEquals("10.0.2.99",list.get(0));assertEquals(253,list.size());assertFalse(list.contains("10.0.2.15"));assertTrue(list.contains("10.0.2.2"));assertFalse(list.contains("10.0.2.0"));assertFalse(list.contains("10.0.2.255"));
        assertEquals("a public stored host is not tried",253,PcFinder.candidates("8.8.8.8",Arrays.asList("192.168.1.20")).size());
        assertTrue(PcFinder.unreachable(new ConnectException("failed to connect")));assertTrue(PcFinder.unreachable(new IOException("x",new NoRouteToHostException())));assertTrue(PcFinder.unreachable(new UnknownHostException("pc")));
        assertTrue(PcFinder.unreachable(new SocketTimeoutException("failed to connect to /10.0.0.9 (port 1) after 5000ms")));
        assertFalse("read timeout",PcFinder.unreachable(new SocketTimeoutException("Read timed out")));assertFalse("pin mismatch",PcFinder.unreachable(new SSLHandshakeException("PC certificate changed")));
        assertFalse("401",PcFinder.unreachable(new DataStore.HttpStatus(401,"x")));assertFalse(PcFinder.unreachable(new IOException("PC connection failed (500).")));
    }
}
