package app.noir.mobile;
import android.animation.*;
import android.content.Context;
import android.content.SharedPreferences;
import android.content.res.ColorStateList;
import android.graphics.*;
import android.graphics.drawable.Drawable;
import android.os.SystemClock;
import android.provider.Settings;
import android.view.*;
import android.view.animation.*;
import android.widget.*;
import java.util.*;

/**
 * Touch-reactive "interactive effects" for the phone: press feedback, haptic ticks, sliding tab selection, bounces and pops,
 * counting numbers, hero parallax and a gold button shine. One gate, enabled(): the setting is on and the system animator
 * scale is not 0. When the gate is closed every helper does nothing and the screens look as they did before.
 * Per device (not per profile); the TV build never uses any of it.
 */
final class NoirTouch {
 private NoirTouch(){}
 /** Tests set this to force the gate open (true) or closed (false); null means the real rule. */
 static volatile Boolean override;
 private static volatile Boolean stored,tv;
 static volatile long lastTick;
 private static final int PRESS=0x7e001032,PULSE=0x7e001033,COUNT=0x7e001034;
 static {
  String[][] words={{"Interactive effects","التأثيرات التفاعلية"},{"Press feedback, sliding tabs and counting numbers","استجابة اللمس والتبويبات المنزلقة والأرقام المتصاعدة"}};
  for(String[] w:words)Loc.AR.putIfAbsent(w[0],w[1]);
 }

 // ---- the gate and the setting ----
 static SharedPreferences prefs(Context c){return ProfileStore.base(c).getSharedPreferences("ui-touch",0);}
 /** The switch in settings (default on). */
 static boolean setting(Context c){Boolean s=stored;if(s==null){s=prefs(c).getBoolean("interactive",true);stored=s;}return s;}
 static void set(Context c,boolean on){stored=on;prefs(c).edit().putBoolean("interactive",on).apply();}
 /** Forgets what was read from storage; the next read goes to the preferences again. */
 static void reload(){stored=null;}
 static boolean enabled(Context c){
  Boolean o=override;if(o!=null)return o;if(c==null)return false;
  Boolean t=tv;if(t==null){t=TvUi.isTv(c);tv=t;}if(t)return false;
  if(!setting(c))return false;
  try{return Settings.Global.getFloat(c.getContentResolver(),Settings.Global.ANIMATOR_DURATION_SCALE,1)>0;}catch(RuntimeException e){return true;}
 }
 static boolean enabled(View v){return enabled(v.getContext());}

 static void whenAttached(View v,Runnable r){
  if(v.isAttachedToWindow()){r.run();return;}
  v.addOnAttachStateChangeListener(new View.OnAttachStateChangeListener(){public void onViewAttachedToWindow(View x){x.removeOnAttachStateChangeListener(this);r.run();}public void onViewDetachedFromWindow(View x){}});
 }

 // ---- 1. press feedback: shrink to .94 on touch down, spring back with a small overshoot ----
 static final float PRESSED=.94f,OVERSHOOT=1.035f;
 /** Called from the card touch listener (Motion.pressScale) while the gate is open. Never consumes the event. */
 static void press(View v,MotionEvent e){
  switch(e.getActionMasked()){
   case MotionEvent.ACTION_DOWN:shrink(v);break;
   case MotionEvent.ACTION_UP:case MotionEvent.ACTION_CANCEL:release(v);break;
   default:break;
  }
 }
 /** Press feedback for a view that has none today (it is on only while the gate is open). */
 @android.annotation.SuppressLint("ClickableViewAccessibility") static void attach(View v){v.setOnTouchListener((view,e)->{if(enabled(view))press(view,e);return false;});}
 private static void stopPress(View v){Object o=v.getTag(PRESS);if(o instanceof ValueAnimator)((ValueAnimator)o).cancel();}
 private static void shrink(View v){
  stopPress(v);ValueAnimator a=ValueAnimator.ofFloat(v.getScaleX(),PRESSED);a.setDuration(110);a.setInterpolator(new DecelerateInterpolator(1.4f));
  a.addUpdateListener(x->{if(!v.isAttachedToWindow()){x.cancel();v.setScaleX(1);v.setScaleY(1);return;}float s=(float)x.getAnimatedValue();v.setScaleX(s);v.setScaleY(s);});
  v.setTag(PRESS,a);a.start();
 }
 private static void release(View v){
  stopPress(v);float from=v.getScaleX();ValueAnimator a=ValueAnimator.ofFloat(0,1);a.setDuration(300);
  boolean[] cancelled={false};
  a.addUpdateListener(x->{if(!v.isAttachedToWindow()){cancelled[0]=true;x.cancel();v.setScaleX(1);v.setScaleY(1);return;}float p=(float)x.getAnimatedValue();float s=p<.45f?from+(OVERSHOOT-from)*out(p/.45f):OVERSHOOT+(1-OVERSHOOT)*smooth((p-.45f)/.55f);v.setScaleX(s);v.setScaleY(s);});
  a.addListener(new AnimatorListenerAdapter(){@Override public void onAnimationCancel(Animator x){cancelled[0]=true;}@Override public void onAnimationEnd(Animator x){if(!cancelled[0]){v.setScaleX(1);v.setScaleY(1);}}});
  v.setTag(PRESS,a);a.start();
 }
 private static float out(float x){return 1-(1-x)*(1-x);}
 private static float smooth(float x){return x*x*(3-2*x);}

 // ---- 2. haptic tick (the system setting decides whether the phone really vibrates) ----
 static void tick(View v){
  if(v==null||!enabled(v))return;long now=SystemClock.uptimeMillis();if(now-lastTick<350)return;lastTick=now;
  v.performHapticFeedback(HapticFeedbackConstants.CLOCK_TICK);
 }

 // ---- 4 and 6. bounce and pops: one scale pulse 1 -> peak -> 1 ----
 static void pulse(View v,float peak,long ms){
  if(v==null||!enabled(v))return;
  whenAttached(v,()->{
   Object o=v.getTag(PULSE);if(o instanceof ValueAnimator)((ValueAnimator)o).cancel();
   ValueAnimator a=ValueAnimator.ofFloat(0,1);a.setDuration(ms);a.setInterpolator(new LinearInterpolator());
   a.addUpdateListener(x->{if(!v.isAttachedToWindow()){x.cancel();return;}float s=1+(peak-1)*(float)Math.sin(Math.PI*(float)x.getAnimatedValue());v.setScaleX(s);v.setScaleY(s);});
   a.addListener(new AnimatorListenerAdapter(){@Override public void onAnimationEnd(Animator x){v.setScaleX(1);v.setScaleY(1);}});
   v.setTag(PULSE,a);a.start();
  });
 }
 /** The newly chosen bottom-bar icon: 1 -> 1.25 -> 1. */
 static void bounce(View icon){pulse(icon,1.25f,300);}
 /** A check or list icon popping into place: 1 -> 1.4 -> 1. */
 static void pop(View v){pulse(v,1.4f,340);}

 // ---- 3. sliding tab selection ----
 /** How a row paints its tabs: the quiet fill of every tab (0 for none), the selected pill and its optional outline. */
 static final class Look{
  final int baseFill,pillFill,stroke;final float radius,strokeWidth;
  Look(int baseFill,int pillFill,int stroke,float radius,float strokeWidth){this.baseFill=baseFill;this.pillFill=pillFill;this.stroke=stroke;this.radius=radius;this.strokeWidth=strokeWidth;}
 }
 /** The row's background: every tab's quiet fill, and the selected pill drawn between the old and the new tab while it slides. Positions come from the tabs' real bounds, so right-to-left, scrolling and any later layout are right by construction. */
 static final class Slide extends Drawable{
  final ViewGroup row;final List<View> items;final Look look;int from=-1,to=-1;float t=1;ValueAnimator animator;
  private final Paint fill=new Paint(Paint.ANTI_ALIAS_FLAG),line=new Paint(Paint.ANTI_ALIAS_FLAG);private final RectF a=new RectF(),b=new RectF();
  Slide(ViewGroup row,List<? extends View> items,Look look){this.row=row;this.items=new ArrayList<>(items);this.look=look;line.setStyle(Paint.Style.STROKE);}
  private boolean placed(int n){if(n<0||n>=items.size())return false;View c=items.get(n);return c.getVisibility()!=View.GONE&&c.getWidth()>0&&c.getHeight()>0;}
  private void edges(int n,RectF r){View c=items.get(n);r.set(c.getLeft(),c.getTop(),c.getRight(),c.getBottom());}
  /** Where the pill is drawn right now, in the row's coordinates; false while the target tab has no place yet. */
  boolean current(RectF out){
   if(!placed(to))return false;edges(to,out);
   if(t<1&&from>=0&&from!=to&&placed(from)){edges(from,a);if(Math.abs(a.top-out.top)<2&&Math.abs(a.bottom-out.bottom)<2){out.left=a.left+(out.left-a.left)*t;out.right=a.right+(out.right-a.right)*t;}}
   return true;
  }
  void go(int target,int source,boolean animate){
   if(animator!=null)animator.cancel();to=target;from=source;
   if(!animate){t=1;invalidateSelf();return;}
   t=0;animator=ValueAnimator.ofFloat(0,1);animator.setDuration(250);animator.setInterpolator(new DecelerateInterpolator(1.5f));
   animator.addUpdateListener(x->{t=(float)x.getAnimatedValue();invalidateSelf();});
   animator.addListener(new AnimatorListenerAdapter(){@Override public void onAnimationEnd(Animator x){t=1;invalidateSelf();}});
   animator.start();
  }
  /** Ends a running slide on the chosen tab (tests, and a row that is torn down). */
  void settle(){if(animator!=null)animator.cancel();t=1;invalidateSelf();}
  boolean sliding(){return animator!=null&&animator.isRunning();}
  @Override public void draw(Canvas canvas){
   if(look.baseFill!=0){fill.setStyle(Paint.Style.FILL);fill.setColor(look.baseFill);for(int n=0;n<items.size();n++)if(placed(n)){edges(n,b);float r=Math.min(look.radius,b.height()/2);canvas.drawRoundRect(b,r,r,fill);}}
   if(!current(b))return;float r=Math.min(look.radius,b.height()/2);fill.setStyle(Paint.Style.FILL);fill.setColor(look.pillFill);canvas.drawRoundRect(b,r,r,fill);
   if(look.strokeWidth>0&&look.stroke!=0){line.setStrokeWidth(look.strokeWidth);line.setColor(look.stroke);float h=look.strokeWidth/2;b.inset(h,h);canvas.drawRoundRect(b,Math.max(0,r-h),Math.max(0,r-h),line);}
  }
  @Override public void setAlpha(int alpha){}
  @Override public void setColorFilter(ColorFilter filter){}
  @Override public int getOpacity(){return PixelFormat.TRANSLUCENT;}
 }
 private static final Map<String,long[]> LAST=new HashMap<>();
 /** Forgets the tab chosen before in every rebuilt row (tests). */
 static void forgetSlides(){LAST.clear();}
 /** The slide installed on a row, if any. */
 static Slide slideOf(View row){Drawable d=row==null?null:row.getBackground();return d instanceof Slide?(Slide)d:null;}
 /**
  * Replaces the tabs' own selected look by a pill that slides from the previously chosen tab to `selected`. A row that is rebuilt on
  * every change (History) passes the same `key`: the choice made just before is remembered. Returns false, leaving the caller's
  * static look in place, when the gate is closed or the selection is not one of the items.
  */
 static boolean slideRow(String key,ViewGroup row,List<? extends View> items,int selected,Look look){
  if(row==null||!enabled(row)||items.isEmpty()||selected<0||selected>=items.size())return false;
  for(View v:items)v.setBackground(null);
  Slide s=slideOf(row);if(s!=null&&!s.items.equals(items))s=null;
  long[] last=LAST.get(key);int from=-1;
  if(s!=null)from=s.to;else if(last!=null&&SystemClock.uptimeMillis()-last[1]<90000&&last[0]>=0&&last[0]<items.size())from=(int)last[0];
  if(s==null){s=new Slide(row,items,look);row.setBackground(s);}
  boolean animate=from>=0&&from!=selected&&from<items.size();
  s.go(selected,from,animate);
  LAST.put(key,new long[]{selected,SystemClock.uptimeMillis()});return true;
 }

 // ---- 5. counting numbers ----
 private static final android.util.LruCache<String,Long> COUNTED=new android.util.LruCache<>(64);
 /** Shows `text` as it is now, and counts its digits up from 0 in 800 ms the first time it is shown (not again for the same key and text within 6 s). */
 static void countText(TextView v,String key,String text){
  settle(v);v.setText(text);
  if(text==null||text.isEmpty()||!enabled(v))return;
  List<int[]> runs=new ArrayList<>();List<Long> targets=new ArrayList<>();
  for(int n=0;n<text.length();){if(Character.isDigit(text.charAt(n))){int e=n;while(e<text.length()&&Character.isDigit(text.charAt(e)))e++;if(e-n<=9){long value=0;for(int k=n;k<e;k++)value=value*10+Character.digit(text.charAt(k),10);if(value>0){runs.add(new int[]{n,e});targets.add(value);}}n=e;}else n++;}
  if(runs.isEmpty())return;
  String id=key+"|"+text;long now=SystemClock.uptimeMillis();Long last=COUNTED.get(id);if(last!=null&&now-last<6000)return;COUNTED.put(id,now);
  // Posted, so anything reading the view in the same pass (and the first frame drawn) sees the exact final text.
  whenAttached(v,()->v.post(()->{
   if(!v.isAttachedToWindow()||!text.contentEquals(v.getText()))return;
   ValueAnimator a=ValueAnimator.ofFloat(0,1);a.setDuration(800);a.setInterpolator(new DecelerateInterpolator(1.6f));
   a.addUpdateListener(x->{if(!v.isAttachedToWindow()){x.cancel();return;}v.setText(frame(text,runs,targets,(float)x.getAnimatedValue()));});
   a.addListener(new AnimatorListenerAdapter(){@Override public void onAnimationEnd(Animator x){if(v.getTag(COUNT)==x)v.setTag(COUNT,null);v.setText(text);}});
   v.setTag(COUNT,a);a.start();
  }));
 }
 /** Ends a count in progress on its exact final text (call before setting new text on a counted view). */
 static void settle(TextView v){Object o=v.getTag(COUNT);if(o instanceof ValueAnimator)((ValueAnimator)o).cancel();}
 /** Forgets which numbers were counted recently (tests). */
 static void forgetCounts(){COUNTED.evictAll();}
 static String frame(String text,List<int[]> runs,List<Long> targets,float p){
  StringBuilder out=new StringBuilder();int at=0;
  for(int k=0;k<runs.size();k++){
   int s=runs.get(k)[0],e=runs.get(k)[1];out.append(text,at,s);
   String digits=Long.toString(Math.round(targets.get(k)*p));char zero=(char)(text.charAt(s)-Character.digit(text.charAt(s),10));
   boolean padded=text.charAt(s)==zero&&e-s>1;
   for(int pad=digits.length();padded&&pad<e-s;pad++)out.append(zero);
   for(int d=0;d<digits.length();d++)out.append((char)(zero+(digits.charAt(d)-'0')));
   at=e;
  }
  return out.append(text,at,text.length()).toString();
 }

 // ---- 7. hero parallax: the image moves at about half the scroll speed and fades slightly ----
 static void parallax(ScrollView scroll,View layer,int maxShift,int height){
  if(scroll==null||layer==null||!enabled(layer))return;
  ViewTreeObserver.OnScrollChangedListener[] listener={null};
  Runnable apply=()->{float y=Math.max(0,scroll.getScrollY());layer.setTranslationY(Math.min(maxShift,y*.5f));layer.setAlpha(1-.45f*Math.min(1,y/Math.max(1,height)));};
  listener[0]=()->{if(!layer.isAttachedToWindow()){scroll.getViewTreeObserver().removeOnScrollChangedListener(listener[0]);return;}apply.run();};
  scroll.getViewTreeObserver().addOnScrollChangedListener(listener[0]);apply.run();
 }

 // ---- 8. gold button shine: one soft sweep of light, once ----
 static void shine(View button,float radius){
  if(button==null||!enabled(button))return;
  whenAttached(button,()->button.postDelayed(()->{
   if(!button.isAttachedToWindow()||button.getWidth()<=0||button.getHeight()<=0)return;
   boolean rtl=button.getLayoutDirection()==View.LAYOUT_DIRECTION_RTL;int w=button.getWidth(),h=button.getHeight();float band=w*.5f;
   float[] progress={0};Paint paint=new Paint(Paint.ANTI_ALIAS_FLAG);Path clip=new Path();clip.addRoundRect(new RectF(0,0,w,h),radius,radius,Path.Direction.CW);
   Drawable glow=new Drawable(){
    @Override public void draw(Canvas canvas){
     float x=-band+(w+band)*progress[0];float from=rtl?w-x:x,to=rtl?w-x-band:x+band;
     paint.setShader(new LinearGradient(from,0,to,0,new int[]{0x00ffffff,0x66ffffff,0x00ffffff},new float[]{0,.5f,1},Shader.TileMode.CLAMP));
     canvas.save();canvas.clipPath(clip);canvas.drawRect(0,0,w,h,paint);canvas.restore();
    }
    @Override public void setAlpha(int alpha){}
    @Override public void setColorFilter(ColorFilter filter){}
    @Override public int getOpacity(){return PixelFormat.TRANSLUCENT;}
   };
   glow.setBounds(0,0,w,h);button.getOverlay().add(glow);
   ValueAnimator a=ValueAnimator.ofFloat(0,1);a.setDuration(700);a.setInterpolator(new AccelerateDecelerateInterpolator());
   a.addUpdateListener(x->{progress[0]=(float)x.getAnimatedValue();glow.invalidateSelf();});
   a.addListener(new AnimatorListenerAdapter(){@Override public void onAnimationEnd(Animator x){button.getOverlay().remove(glow);}});
   a.start();
  },250));
 }

 // ---- 6. an episode that was just marked watched pops its check on the next screen that shows it ----
 private static final Map<String,Long> WATCHED=new HashMap<>();
 static void watched(Context c,Collection<String> ids){if(!enabled(c))return;long now=SystemClock.uptimeMillis();for(String id:ids)WATCHED.put(id,now);}
 static boolean fresh(String id){Long at=WATCHED.remove(id);return at!=null&&SystemClock.uptimeMillis()-at<5000;}

 // ---- the switch in settings ----
 static View settingRow(MainActivity a){
  Switch toggle=new Switch(a);toggle.setChecked(setting(a));toggle.setTag("interactive-effects-switch");toggle.setContentDescription(Loc.t("Interactive effects"));
  toggle.setThumbTintList(new ColorStateList(new int[][]{{android.R.attr.state_checked},{}},new int[]{MainActivity.GOLD,MainActivity.MUTED}));
  toggle.setTrackTintList(new ColorStateList(new int[][]{{android.R.attr.state_checked},{}},new int[]{0x66e4c084,0x33ffffff}));
  toggle.setOnCheckedChangeListener((b,on)->set(a,on));
  View row=PhoneExperience.rowView(a,"sliders","Interactive effects","Press feedback, sliding tabs and counting numbers",toggle::toggle);
  row.setTag("interactive-effects");
  if(row instanceof LinearLayout){LinearLayout line=(LinearLayout)row;line.removeViewAt(line.getChildCount()-1);line.addView(toggle,new LinearLayout.LayoutParams(-2,-2));}
  return row;
 }
}
