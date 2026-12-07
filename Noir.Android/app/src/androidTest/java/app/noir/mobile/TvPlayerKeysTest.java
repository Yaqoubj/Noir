package app.noir.mobile;
import org.junit.Test;
import static app.noir.mobile.TvPlayerKeys.Action.*;
import static org.junit.Assert.*;

/** The TV remote in the player: the seek bar takes ◀ ▶, holding a direction speeds up, and ▲ ▼ move between the bar and the buttons. */
public final class TvPlayerKeysTest {
    static final int BACK=4,UP=19,DOWN=20,LEFT=21,RIGHT=22,OK=23,PLAY_PAUSE=85,REWIND=89,FORWARD=90;
    static TvPlayerKeys.Action press(int key,boolean controls,boolean panel,boolean timeline){return TvPlayerKeys.action(key,true,0,controls,panel,false,false,timeline);}

    @Test public void hiddenControlsSeekAndOpenPanels(){
        assertEquals(SEEK_BACK,press(LEFT,false,false,false));assertEquals(SEEK_FORWARD,press(RIGHT,false,false,false));
        assertEquals(SHOW_TOGGLE,press(OK,false,false,false));assertEquals(TRACKS,press(UP,false,false,false));assertEquals(CHAPTERS,press(DOWN,false,false,false));assertEquals(EXIT,press(BACK,false,false,false));
    }
    @Test public void seekBarTakesLeftRightAndOkPlaysOrPauses(){
        assertEquals(SEEK_BACK,press(LEFT,true,false,true));assertEquals(SEEK_FORWARD,press(RIGHT,true,false,true));assertEquals(TOGGLE,press(OK,true,false,true));
        // Held: every repeat is another step, and letting go lands the seek.
        assertEquals(SEEK_FORWARD,TvPlayerKeys.action(RIGHT,true,7,true,false,false,true,true));assertEquals(COMMIT_SEEK,TvPlayerKeys.action(RIGHT,false,0,true,false,false,true,true));
    }
    @Test public void buttonsKeepLeftRightAndUpDownMoveTheFocus(){
        // NONE leaves the key to Android, which moves the focus between the buttons and up to the seek bar.
        assertEquals(NONE,press(LEFT,true,false,false));assertEquals(NONE,press(RIGHT,true,false,false));assertEquals(ACTIVATE,press(OK,true,false,false));
        for(boolean timeline:new boolean[]{false,true}){assertEquals(NONE,press(UP,true,false,timeline));assertEquals(NONE,press(DOWN,true,false,timeline));}
        assertEquals(HIDE_CONTROLS,press(BACK,true,false,false));assertEquals(HIDE_CONTROLS,press(BACK,true,false,true));
    }
    @Test public void openPanelKeepsItsKeys(){
        assertEquals(NONE,press(LEFT,true,true,false));assertEquals(NONE,press(UP,true,true,false));assertEquals(ACTIVATE,press(OK,true,true,false));assertEquals(CLOSE_PANEL,press(BACK,true,true,false));
        // The remote's own rewind and forward keys seek wherever the focus is.
        assertEquals(SEEK_BACK,press(REWIND,true,true,false));assertEquals(SEEK_FORWARD,press(FORWARD,true,false,false));assertEquals(TOGGLE,press(PLAY_PAUSE,true,true,false));
    }
    @Test public void holdingADirectionSpeedsUp(){
        assertEquals(10,TvPlayerKeys.seekSeconds(10,0));assertEquals(10,TvPlayerKeys.seekSeconds(10,999));assertEquals(30,TvPlayerKeys.seekSeconds(10,1000));assertEquals(60,TvPlayerKeys.seekSeconds(10,3000));assertEquals(120,TvPlayerKeys.seekSeconds(10,6000));assertEquals(120,TvPlayerKeys.seekSeconds(10,60000));
        // The chosen step is never made smaller by holding, and stays inside 5–60 seconds.
        assertEquals(60,TvPlayerKeys.seekSeconds(60,1000));assertEquals(5,TvPlayerKeys.seekSeconds(1,0));assertEquals(60,TvPlayerKeys.seekSeconds(300,0));
        // A two-hour film from start to end while holding ▶: the remote repeats about every 50 ms.
        double position=0;long held=0;while(position<7199&&held<60000){position=TvPlayerKeys.target(position,1,TvPlayerKeys.seekSeconds(10,held),7200);held+=50;}
        assertTrue("End of a two-hour film reached in "+held+" ms",held<=15000);
    }
    @Test public void targetStaysInsideTheVideo(){
        assertEquals(0,TvPlayerKeys.target(5,-1,10,100),0);assertEquals(99.7,TvPlayerKeys.target(95,1,10,100),.001);assertEquals(170,TvPlayerKeys.target(50,1,120,7200),0);assertEquals("An unknown length is not an end",60,TvPlayerKeys.target(50,1,10,0),0);assertEquals(0,TvPlayerKeys.target(5,-1,10,0),0);
    }
}
