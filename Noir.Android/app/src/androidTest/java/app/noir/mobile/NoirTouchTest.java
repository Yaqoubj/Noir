package app.noir.mobile;
import android.graphics.RectF;
import android.os.SystemClock;
import android.view.*;
import android.widget.*;
import org.json.*;
import org.junit.*;
import java.util.*;
import static org.junit.Assert.*;

/** Interactive effects on the phone: the gate, press feedback, sliding tab selection (English and Arabic), counting numbers and the setting. */
public final class NoirTouchTest {
 AuditPhoneFixture f;
 @Before public void setup()throws Exception{f=new AuditPhoneFixture();NoirTouch.override=null;NoirTouch.forgetCounts();NoirTouch.forgetSlides();}
 @After public void cleanup()throws Exception{NoirTouch.override=null;NoirTouch.set(f.real,true);NoirTouch.reload();NoirTouch.forgetSlides();if(f!=null)f.close();}
 static View tagged(View root,Object tag){return AuditPhoneFixture.find(root,v->tag.equals(v.getTag()));}
 static String text(View v){return v instanceof TextView?((TextView)v).getText().toString():"";}
 List<JSONObject> show(String id)throws Exception{String now=java.time.Instant.now().toString();List<JSONObject> eps=new ArrayList<>();for(int e=1;e<=2;e++){JSONObject i=new JSONObject().put("id",id+"-e"+e).put("group",id).put("title","Touch "+id).put("movie",false).put("imdb","tt9800"+Math.abs(id.hashCode()%1000)).put("season",1).put("episode",e).put("episodeTitle","Episode "+e).put("airsAt","2024-01-0"+e+"T00:00:00Z").put("inLibrary",true);if(e==1)i.put("viewings",new JSONArray().put(new JSONObject().put("id","touch-v-"+id).put("watchedAt",now).put("source","Android")));eps.add(i);}return f.data.rememberPhoneItems(eps);}
 /** The pill must sit exactly on the chosen tab's bounds. */
 static void assertOn(NoirTouch.Slide slide,View tab){RectF at=new RectF();assertTrue("The pill has a place",slide.current(at));assertEquals(tab.getLeft(),at.left,.5f);assertEquals(tab.getRight(),at.right,.5f);assertEquals(tab.getTop(),at.top,.5f);assertEquals(tab.getBottom(),at.bottom,.5f);}

 @Test public void theGateFollowsTheOverrideAndTheSetting()throws Exception{
  NoirTouch.override=false;assertFalse(NoirTouch.enabled(f.real));NoirTouch.override=true;assertTrue(NoirTouch.enabled(f.real));
  NoirTouch.override=null;NoirTouch.set(f.real,false);assertFalse("The setting off closes the gate",NoirTouch.enabled(f.real));
  NoirTouch.set(f.real,true);NoirTouch.reload();
  boolean animations=android.provider.Settings.Global.getFloat(f.real.getContentResolver(),android.provider.Settings.Global.ANIMATOR_DURATION_SCALE,1)>0;
  assertEquals("On when the setting is on and system animations are on",animations,NoirTouch.enabled(f.real));
 }

 @Test public void closedGateLeavesEverythingAsItWas()throws Exception{
  NoirTouch.override=false;show("closed");MainActivity a=f.launch(MainActivity.class);List<View> chips=new ArrayList<>();
  f.ui(()->{LinearLayout line=new LinearLayout(a);for(int n=0;n<3;n++){TextView c=new TextView(a);c.setText("T"+n);c.setBackgroundColor(0xff123456);chips.add(c);line.addView(c);}a.body.addView(line);
   assertFalse("No slide",NoirTouch.slideRow("closed",line,chips,1,new NoirTouch.Look(0,0xffffffff,0,10,0)));assertNull(NoirTouch.slideOf(line));assertNotNull("The tabs keep their own look",chips.get(0).getBackground());
   TextView n=new TextView(a);NoirTouch.countText(n,"closed","42 episodes");assertEquals("42 episodes",text(n));View v=new View(a);NoirTouch.pulse(v,1.4f,200);NoirTouch.pop(v);assertEquals(1f,v.getScaleX(),0);
   a.page="History";a.detail="";a.premium.historyView="Up next";a.render();View tabs=tagged(a.body,"history-tabs");assertNotNull(tabs);assertNull("History tabs keep their chips' own look",NoirTouch.slideOf(tabs));assertNotNull(((ViewGroup)tabs).getChildAt(0).getBackground());});
 }

 @Test public void openGateSlidesTheDownloadsTabsToTheChosenOneInEnglishAndArabic()throws Exception{
  for(String language:new String[]{"en","ar"}){
   f.data.pref("language",language);Loc.use(f.data);NoirTouch.override=true;
   DownloadHubActivity h=f.launch(DownloadHubActivity.class);View[] row={null};
   f.ui(()->{h.update();row[0]=h.tabRow;NoirTouch.Slide s=NoirTouch.slideOf(h.tabRow);assertNotNull("The tab row has the sliding pill",s);assertOn(s,h.tabs.get("queue"));
    for(LinearLayout t:h.tabs.values())assertNull("Tabs paint nothing themselves",t.getBackground());
    if(language.equals("ar"))assertTrue("Arabic puts the first tab at the right",h.tabs.get("queue").getLeft()>h.tabs.get("ready").getLeft());});
   for(String to:new String[]{"phone","ready","queue"}){
    View[] target={null};NoirTouch.Slide[] slide={null};
    f.ui(()->{slide[0]=NoirTouch.slideOf(h.tabRow);View from=h.tabs.get(h.tab);h.select(to);target[0]=h.tabs.get(to);RectF at=new RectF();assertTrue(slide[0].current(at));assertEquals("The slide starts on the old tab",from.getLeft(),at.left,.5f);assertTrue(h.tabs.get(to).isSelected());});
    f.until(()->!slide[0].sliding());
    f.ui(()->assertOn(slide[0],target[0]));
   }
   f.ui(()->{h.finish();});f.idle();
  }
 }

 @Test public void historyTabsSlideToTheChosenOneInEnglishAndArabic()throws Exception{
  show("hist");
  for(String language:new String[]{"en","ar"}){
   f.data.pref("language",language);Loc.use(f.data);NoirTouch.override=true;NoirTouch.forgetSlides();
   MainActivity a=f.launch(MainActivity.class);String[] order={"Up next","Shows","Stats","Upcoming"};
   f.ui(()->{a.page="History";a.detail="";a.premium.historyView=order[0];a.render();});f.idle();
   for(int n=1;n<order.length;n++){
    String choice=order[n];NoirTouch.Slide[] slide={null};View[] chip={null};
    f.ui(()->{a.premium.historyView=choice;a.render();ViewGroup tabs=(ViewGroup)tagged(a.body,"history-tabs");assertNotNull(tabs);slide[0]=NoirTouch.slideOf(tabs);assertNotNull("History tabs have the sliding pill",slide[0]);int at=Arrays.asList(PhoneTracker.TABS).indexOf(choice);chip[0]=tabs.getChildAt(at);assertNull(chip[0].getBackground());});
    f.until(()->{ViewGroup tabs=(ViewGroup)tagged(a.body,"history-tabs");return tabs!=null&&chip[0].getWidth()>0&&NoirTouch.slideOf(tabs)!=null&&!NoirTouch.slideOf(tabs).sliding();});
    f.ui(()->{ViewGroup tabs=(ViewGroup)tagged(a.body,"history-tabs");NoirTouch.Slide now=NoirTouch.slideOf(tabs);int at=Arrays.asList(PhoneTracker.TABS).indexOf(choice);assertOn(now,tabs.getChildAt(at));assertTrue(tabs.getChildAt(at).getLayoutDirection()==(language.equals("ar")?View.LAYOUT_DIRECTION_RTL:View.LAYOUT_DIRECTION_LTR));});
   }
   f.ui(a::finish);f.idle();
  }
 }

 @Test public void countingEndsOnTheExactTextAndOnlyDigitsMove()throws Exception{
  MainActivity a=f.launch(MainActivity.class);TextView[] views={null,null};String text="12 episodes · 3 h watched";NoirTouch.override=true;
  List<String> seen=Collections.synchronizedList(new ArrayList<>());
  f.ui(()->{views[0]=new TextView(a);a.body.addView(views[0]);NoirTouch.countText(views[0],"count-test",text);assertEquals("The final text is set at once",text,text(views[0]));});
  long end=SystemClock.elapsedRealtime()+1600;while(SystemClock.elapsedRealtime()<end){f.ui(()->seen.add(text(views[0])));Thread.sleep(30);}
  String skeleton=text.replaceAll("\\d+","#");for(String s:new ArrayList<>(seen))assertEquals("Only digits move: "+s,skeleton,s.replaceAll("\\d+","#"));
  assertEquals("It ends on the exact text",text,seen.get(seen.size()-1));assertEquals(text,text(views[0]));
  // The same text again within a few seconds does not count again.
  List<String> again=Collections.synchronizedList(new ArrayList<>());
  f.ui(()->{views[1]=new TextView(a);a.body.addView(views[1]);NoirTouch.countText(views[1],"count-test",text);});
  for(int n=0;n<12;n++){f.ui(()->again.add(text(views[1])));Thread.sleep(40);}
  for(String s:again)assertEquals("No recount for the same text",text,s);
  // Frames: a pure check of the counting text, including Arabic-Indic digits and zero padding.
  List<int[]> runs=List.of(new int[]{0,2},new int[]{text.indexOf('3'),text.indexOf('3')+1});
  assertEquals("0 episodes · 0 h watched",NoirTouch.frame(text,runs,List.of(12L,3L),0f));assertEquals(text,NoirTouch.frame(text,runs,List.of(12L,3L),1f));
  assertEquals("٦ حلقة",NoirTouch.frame("١٢ حلقة",List.of(new int[]{0,2}),List.of(12L),.5f));assertEquals("١٢ حلقة",NoirTouch.frame("١٢ حلقة",List.of(new int[]{0,2}),List.of(12L),1f));
  List<int[]> clock=List.of(new int[]{0,2},new int[]{3,5});assertEquals("Zero-padded numbers keep their width","00:00",NoirTouch.frame("05:07",clock,List.of(5L,7L),0f));assertEquals("05:07",NoirTouch.frame("05:07",clock,List.of(5L,7L),1f));
 }

 @Test public void pressShrinksAndSpringsBackWithoutBreakingTheClick()throws Exception{
  NoirTouch.override=true;MainActivity a=f.launch(MainActivity.class);int[] clicks={0};Button[] b={null};
  f.ui(()->{b[0]=a.button("Press me",()->clicks[0]++,true);a.body.addView(b[0]);});f.idle();
  long t0=SystemClock.uptimeMillis();
  f.ui(()->b[0].dispatchTouchEvent(MotionEvent.obtain(t0,t0,MotionEvent.ACTION_DOWN,6,6,0)));Thread.sleep(260);
  float[] pressed={0};f.ui(()->pressed[0]=b[0].getScaleX());assertEquals("Shrinks to about .94",.94f,pressed[0],.02f);
  f.ui(()->b[0].dispatchTouchEvent(MotionEvent.obtain(t0,t0+260,MotionEvent.ACTION_UP,6,6,0)));
  f.until(()->b[0].getScaleX()==1f&&b[0].getScaleY()==1f);assertEquals("The click still happens",1,clicks[0]);
  // A cancelled touch (a row that starts scrolling) springs back too, with no click.
  long t1=SystemClock.uptimeMillis();f.ui(()->b[0].dispatchTouchEvent(MotionEvent.obtain(t1,t1,MotionEvent.ACTION_DOWN,6,6,0)));Thread.sleep(200);
  f.ui(()->b[0].dispatchTouchEvent(MotionEvent.obtain(t1,t1+200,MotionEvent.ACTION_CANCEL,6,6,0)));f.until(()->b[0].getScaleX()==1f);assertEquals(1,clicks[0]);
  // With the gate closed the old light press (.96) is all that is left.
  NoirTouch.override=false;long t2=SystemClock.uptimeMillis();f.ui(()->b[0].dispatchTouchEvent(MotionEvent.obtain(t2,t2,MotionEvent.ACTION_DOWN,6,6,0)));Thread.sleep(260);f.ui(()->pressed[0]=b[0].getScaleX());assertEquals(Motion.enabled(b[0])?.96f:1f,pressed[0],.02f);
  f.ui(()->b[0].dispatchTouchEvent(MotionEvent.obtain(t2,t2+260,MotionEvent.ACTION_CANCEL,6,6,0)));
 }

 @Test public void theSettingSwitchPersists()throws Exception{
  NoirTouch.set(f.real,true);NoirTouch.reload();MainActivity a=f.launch(MainActivity.class);Switch[] s={null};
  f.ui(()->{a.page="Settings";a.detail="";a.render();s[0]=(Switch)tagged(a.body,"interactive-effects-switch");assertNotNull("Settings has the Interactive effects switch",s[0]);assertTrue("On by default",s[0].isChecked());
   View row=tagged(a.body,"interactive-effects");assertNotNull(row);assertTrue(AuditPhoneFixture.find(row,v->text(v).equals(Loc.t("Interactive effects")))!=null);s[0].toggle();assertFalse(s[0].isChecked());});
  NoirTouch.reload();assertFalse("The choice is stored",NoirTouch.setting(f.real));assertFalse(NoirTouch.prefs(f.real).getBoolean("interactive",true));
  f.ui(()->{a.page="Settings";a.render();Switch again=(Switch)tagged(a.body,"interactive-effects-switch");assertFalse("Off after the page is built again",again.isChecked());View row=tagged(a.body,"interactive-effects");assertTrue(row.performClick());assertTrue("The whole row toggles it",again.isChecked());});
  NoirTouch.reload();assertTrue(NoirTouch.setting(f.real));
  f.data.pref("language","ar");Loc.use(f.data);f.ui(()->{a.page="Settings";a.render();assertNotNull(AuditPhoneFixture.find(a.body,v->text(v).equals("التأثيرات التفاعلية")));});
 }
}
