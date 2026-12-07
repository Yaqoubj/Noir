package app.noir.mobile;

import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import android.util.Log;
import java.util.Map;

/**
 * Field diagnostics for a slow device, off unless asked for from a computer:
 * {@code adb shell setprop log.tag.NoirPlayer DEBUG}, then restart Noir. While on, the player logs in detail and this
 * watcher writes to the "NoirDiag" log tag where the screen thread is stuck (when it has not answered for 3 seconds)
 * and what every busy worker is doing. It costs nothing when off: no thread is started.
 */
final class NoirDiag {
    static boolean on(){return Log.isLoggable("NoirPlayer",Log.DEBUG);}
    static void start(){
        if(!on())return;
        Thread watcher=new Thread(()->{
            Handler main=new Handler(Looper.getMainLooper());final long[] beat={SystemClock.uptimeMillis()};final boolean[] asked={false};
            while(true){
                try{Thread.sleep(1500);}catch(InterruptedException e){return;}
                if(!asked[0]){asked[0]=true;main.post(()->{beat[0]=SystemClock.uptimeMillis();asked[0]=false;});}
                long late=SystemClock.uptimeMillis()-beat[0];Thread screen=Looper.getMainLooper().getThread();
                for(Map.Entry<Thread,StackTraceElement[]> e:Thread.getAllStackTraces().entrySet()){
                    Thread t=e.getKey();if(t==Thread.currentThread())continue;
                    boolean stuck=t==screen&&late>3000,busy=t!=screen&&t.getState()==Thread.State.RUNNABLE&&e.getValue().length>0&&!idle(e.getValue()[0]);
                    if(!stuck&&!busy)continue;
                    StringBuilder b=new StringBuilder(t.getName()).append(' ').append(t.getState());if(t==screen)b.append(" late=").append(late).append("ms");
                    int n=0;for(StackTraceElement s:e.getValue()){if(n++>=16)break;b.append("\n  ").append(s);}
                    Log.i("NoirDiag",b.toString());
                }
            }
        },"noir-diag");
        watcher.setDaemon(true);watcher.start();
    }
    /** Logs who asked for an expensive operation (the three callers above it). */
    static void caller(String what){StackTraceElement[] s=new Throwable().getStackTrace();StringBuilder b=new StringBuilder(what).append(" on ").append(Thread.currentThread().getName());for(int n=2;n<Math.min(s.length,6);n++)b.append(" < ").append(s[n].getMethodName()).append(':').append(s[n].getLineNumber());Log.i("NoirDiag",b.toString());}
    // A worker parked in a native wait (socket accept, message queue, binder) is not doing work.
    private static boolean idle(StackTraceElement top){String m=top.getClassName()+"."+top.getMethodName();return m.contains("nativePollOnce")||m.contains("accept")||m.contains("Object.wait")||m.contains("Unsafe.park")||m.contains("epollWait")||m.contains("Thread.sleep")||m.contains("ReferenceQueue")||m.contains("Daemons")||m.contains("VMDebug");}
}
