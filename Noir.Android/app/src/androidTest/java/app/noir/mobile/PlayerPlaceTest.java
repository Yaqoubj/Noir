package app.noir.mobile;
import android.app.Instrumentation;
import android.content.Intent;
import android.os.SystemClock;
import androidx.test.platform.app.InstrumentationRegistry;
import org.json.JSONObject;
import org.junit.*;
import java.util.UUID;
import static org.junit.Assert.*;

/** Where a video opens, and what Incognito keeps out of the history. Runs against the generated fixture video. */
public final class PlayerPlaceTest {
    final Instrumentation test=InstrumentationRegistry.getInstrumentation();DataStore data;JSONObject item;String id;
    @Before public void fixture()throws Exception{
        Incognito.set(test.getTargetContext(),false);data=NoirApp.data;if(!data.paired())data.pair(TestRunner.arguments.getString("pairUri"));else data.sync();
        item=DataStore.objects(data.items()).stream().filter(i->i.optString("title").equals("Bright pattern fixture")).findFirst().orElseThrow(()->new AssertionError("Missing generated Bright pattern fixture"));id=item.optString("id");
    }
    @After public void incognitoOff(){Incognito.set(test.getTargetContext(),false);}
    PlayerActivity open()throws Exception{
        PlayerActivity p=(PlayerActivity)test.startActivitySync(new Intent(test.getTargetContext(),PlayerActivity.class).putExtra("id",id).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK));
        for(int n=0;n<360&&(p.player==null||!p.player.isPlaying()||!p.player.isSeekable());n++)Thread.sleep(250);assertTrue("Player starts",p.player!=null&&p.player.isPlaying());return p;
    }
    // Waits for the screen to be gone: a player still closing while the next one opens is a different situation from the one each test sets up.
    void close(PlayerActivity p)throws Exception{test.runOnMainSync(()->{if(!p.isFinishing())p.finish();});long end=SystemClock.elapsedRealtime()+10000;while(!p.isDestroyed()&&SystemClock.elapsedRealtime()<end)Thread.sleep(50);Thread.sleep(500);}
    void place(double seconds){data.progress(id,UUID.randomUUID().toString(),seconds,item.optDouble("duration",0),false);assertEquals(seconds,saved(),.5);}
    /** The first time the player reports once the picture moves: 0 is reported until then. */
    static double firstTime(PlayerActivity p)throws Exception{long end=SystemClock.elapsedRealtime()+15000;while(SystemClock.elapsedRealtime()<end){double t=p.player.getTime()/1000d;if(t>.5)return t;Thread.sleep(20);}return -1;}
    double saved(){JSONObject progress=data.item(id).optJSONObject("progress");return progress==null?-1:progress.optDouble("position",-1);}

    @Test public void opensAtTheSavedPlaceInsteadOfJumpingThere()throws Exception{
        place(120);PlayerActivity p=open();
        try{
            assertTrue("The player is told the place before it starts",p.resumeAtStart);
            // The first moving time must already be the saved place: starting at 0:00 and jumping is what made a slow stream restart over and over.
            double first=firstTime(p);assertTrue("Playback begins at the saved place (first time "+first+" s)",first>=118&&first<135);
            PlayerResumeTest.waitUi(()->p.resume==0,10000,"The resume is settled");
            test.runOnMainSync(()->p.save(true));assertTrue("The place is never saved back as the beginning ("+saved()+" s)",saved()>=119);
        }finally{close(p);}
    }
    @Test public void aResumeThatNeverArrivesLeavesTheSavedPlaceAlone()throws Exception{
        place(60);PlayerActivity p=open();
        try{
            firstTime(p);PlayerResumeTest.waitUi(()->p.resume==0,10000,"The resume is settled");
            // The state a stream that cannot jump ends in: the tries run out far from the wanted place.
            test.runOnMainSync(()->{p.resume=300;p.resumeTries=100000;});PlayerResumeTest.waitUi(()->p.resume==0,5000,"The player gives up");assertEquals(300,p.resumeLost,0);
            double before=saved();Thread.sleep(3000);test.runOnMainSync(()->p.save(true));assertEquals("Watching on from an earlier place does not replace the saved one",before,saved(),.01);
            test.runOnMainSync(()->p.seek(120));PlayerResumeTest.waitPosition(p,120);test.runOnMainSync(()->p.save(true));assertEquals("A place the viewer picks is saved",120,saved(),3);
        }finally{close(p);}
    }
    @Test public void incognitoLeavesThePlaceAndHistoryAsTheyWere()throws Exception{
        place(60);Incognito.set(test.getTargetContext(),true);PlayerActivity p=open();
        try{
            assertTrue(p.incognito);double first=firstTime(p);assertTrue("It still opens at the saved place (first time "+first+" s)",first>=58&&first<75);
            test.runOnMainSync(()->p.seek(120));PlayerResumeTest.waitPosition(p,120);Thread.sleep(1500);test.runOnMainSync(()->p.save(true));
            assertEquals("Seeking and watching leave the saved place alone",60,saved(),.5);assertTrue("Nothing was written",p.savedAt<0);
            assertEquals(Loc.t("Finished · not saved (Incognito)"),p.finishedText());
        }finally{close(p);}
        assertEquals("Leaving the player saves nothing either",60,saved(),.5);assertFalse("Not marked watched",data.item(id).optJSONObject("progress").optBoolean("completed"));
        // Off again: the same steps are saved.
        Incognito.set(test.getTargetContext(),false);PlayerActivity again=open();
        // Asked for at once, while the video is still opening and its length is not known yet.
        try{assertFalse(again.incognito);test.runOnMainSync(()->again.seek(120));PlayerResumeTest.waitPosition(again,120);test.runOnMainSync(()->again.save(true));assertEquals("With Incognito off the place is saved",120,saved(),3);}finally{close(again);}
    }
}
