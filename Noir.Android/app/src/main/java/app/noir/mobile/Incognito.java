package app.noir.mobile;
import android.content.Context;
import android.graphics.drawable.GradientDrawable;
import android.widget.TextView;

/**
 * Incognito: while it is on, this device plays without remembering. The player saves no place, adds nothing to
 * history and marks nothing watched, so nothing reaches Continue watching, the PC or a history service either.
 * What you do on purpose (mark watched, add to a list, rate) still works.
 *
 * It belongs to the device, not to a profile, and stays on until it is turned off: switching profile or restarting
 * can't quietly start recording again. Every screen that plays or lists what you watch shows the mark while it is on.
 */
final class Incognito {
    private Incognito(){}
    private static volatile Boolean cached;
    static android.content.SharedPreferences prefs(Context c){return ProfileStore.base(c).getSharedPreferences("incognito",Context.MODE_PRIVATE);}
    static boolean on(Context c){Boolean v=cached;if(v==null){v=prefs(c).getBoolean("on",false);cached=v;}return v;}
    // Written before it takes effect anywhere: a crash right after turning it on must not leave recording running.
    static void set(Context c,boolean on){prefs(c).edit().putBoolean("on",on).commit();cached=on;}
    /** The small gold-outlined mark shown wherever it matters that nothing is being saved. */
    static TextView mark(Context c,float size){TextView v=new TextView(c);v.setText(Loc.t("Incognito"));v.setTextSize(size);v.setTextColor(MainActivity.GOLD);v.setSingleLine();float d=c.getResources().getDisplayMetrics().density;v.setPadding(Math.round(10*d),Math.round(4*d),Math.round(10*d),Math.round(4*d));GradientDrawable b=new GradientDrawable();b.setCornerRadius(20*d);b.setColor(0xCC141416);b.setStroke(Math.max(1,Math.round(d)),MainActivity.GOLD);v.setBackground(b);v.setContentDescription(Loc.t("Incognito is on · nothing you watch is saved"));return v;}
}
