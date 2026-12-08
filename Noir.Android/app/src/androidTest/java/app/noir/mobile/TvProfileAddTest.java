package app.noir.mobile;
import android.content.*;
import androidx.test.platform.app.InstrumentationRegistry;
import org.json.*;
import org.junit.Test;
import java.io.File;
import java.util.List;
import java.util.UUID;
import static org.junit.Assert.*;

/** Add profile and Remove on the TV's "Who's watching?": the TV takes a copy of a profile that exists on the PC. */
public final class TvProfileAddTest {
    Context isolated(){Context app=InstrumentationRegistry.getInstrumentation().getTargetContext();File root=new File(app.getFilesDir(),"tv-add-test-"+UUID.randomUUID());root.mkdirs();return new ContextWrapper(app){@Override public Context getApplicationContext(){return this;}@Override public File getFilesDir(){return root;}@Override public File getCacheDir(){return new File(root,"cache");}@Override public File getExternalFilesDir(String type){return new File(root,"external");}@Override public SharedPreferences getSharedPreferences(String name,int mode){return super.getSharedPreferences(root.getName()+name,mode);}};}
    static JSONObject pc(String id,String name,String color,boolean locked){JSONObject o=new JSONObject();DataStore.put(o,"id",id);DataStore.put(o,"name",name);DataStore.put(o,"color",color);DataStore.put(o,"locked",locked);DataStore.put(o,"hostId","host-1");return o;}
    static JSONArray both(){return new JSONArray().put(pc("pc-a","Family","#7AA7FF",false)).put(pc("pc-b","Kids","#E4C084",true)).put(new JSONObject());}

    @Test public void offersOnlyThePcProfilesThisTvLacks(){
        Context c=isolated();ProfileStore p=new ProfileStore(c);
        assertEquals("An unpaired TV profile holds none of them",2,TvProfilesActivity.missing(both(),p.list()).size());
        assertTrue("No answer from the PC offers nothing",TvProfilesActivity.missing(null,p.list()).isEmpty());
        p.link(p.current(),"pc-a","Family","#7AA7FF","host-1");
        List<JSONObject> left=TvProfilesActivity.missing(both(),p.list());assertEquals(1,left.size());assertEquals("pc-b",left.get(0).optString("id"));
        // The TV's first profile is still named "Default": it shows the PC profile it holds.
        assertEquals("Family",TvProfilesActivity.displayName(p.get(p.current())));
        JSONObject own=new JSONObject();DataStore.put(own,"name","Guest");DataStore.put(own,"pcProfileName","Family");assertEquals("A name given on the TV wins","Guest",TvProfilesActivity.displayName(own));
    }
    @Test public void addedProfileIsLinkedKeepsItsPinAndTheStreamSettings()throws Exception{
        Context c=isolated();ProfileStore p=new ProfileStore(c);DataStore data=new DataStore(c);
        PhoneDownloadSettings open=new PhoneDownloadSettings(data.context);JSONObject settings=open.load();DataStore.put(settings,"torrentUploadKB",777);open.save(settings);
        String made=TvProfilesActivity.adopt(p,data.context,pc("pc-b","  Kids  ","#7AA7FF",true),"1234");
        JSONObject saved=p.get(made);assertEquals("Kids",saved.optString("name"));assertEquals("#7AA7FF",saved.optString("color"));assertEquals("pc-b",saved.optString("pcProfileId"));assertEquals("host-1",saved.optString("hostId"));
        assertTrue("Opens with the PC's PIN",p.checkPin(made,"1234"));assertFalse(p.checkPin(made,"0000"));
        assertEquals("Stream settings come along",777,new PhoneDownloadSettings(ProfileStore.context(c,made)).load().optInt("torrentUploadKB"));
        assertEquals("Adding does not switch by itself",ProfileStore.DEFAULT,p.current());assertEquals(2,p.list().length());
        JSONArray pcList=new JSONArray().put(pc("pc-b","Kids","#7AA7FF",true));assertTrue("An added profile is not offered again",TvProfilesActivity.missing(pcList,p.list()).isEmpty());
    }
    @Test public void oddNameOrColourFromThePcStillMakesAProfile()throws Exception{
        Context c=isolated();ProfileStore p=new ProfileStore(c);DataStore data=new DataStore(c);
        StringBuilder longName=new StringBuilder();for(int n=0;n<120;n++)longName.append('n');
        JSONObject blank=p.get(TvProfilesActivity.adopt(p,data.context,pc("pc-c","","red",false),""));assertEquals(Loc.t("Profile"),blank.optString("name"));assertEquals("#E4C084",blank.optString("color"));assertEquals("",blank.optString("pinHash"));
        assertEquals(80,p.get(TvProfilesActivity.adopt(p,data.context,pc("pc-d",longName.toString(),"#7AA7FF",false),"")).optString("name").length());
    }
    @Test public void removeDeletesTheCopyButNeverTheOpenProfile()throws Exception{
        Context c=isolated();ProfileStore p=new ProfileStore(c);DataStore data=new DataStore(c);JSONArray pcList=new JSONArray().put(pc("pc-b","Kids","#7AA7FF",false));
        String made=TvProfilesActivity.adopt(p,data.context,pcList.optJSONObject(0),"");File folder=ProfileStore.context(c,made).getFilesDir();assertTrue(folder.isDirectory());
        assertThrows("The open profile stays",IllegalArgumentException.class,()->p.delete(p.current(),true));
        p.delete(made,true);
        assertEquals(1,p.list().length());assertEquals(ProfileStore.DEFAULT,p.current());assertFalse("Nothing of the removed profile is left on the TV",new File(folder,"phone-download-settings.enc").exists());
        assertFalse(folder.exists());assertEquals("It can be added again",1,TvProfilesActivity.missing(pcList,p.list()).size());
    }
    // The first profile keeps its files beside the shared ones: erasing it must leave the profile list, the PC pairing and the other profiles.
    @Test public void removingTheFirstProfileKeepsThePairingAndTheOtherProfiles()throws Exception{
        Context c=isolated();ProfileStore p=new ProfileStore(c);DataStore data=new DataStore(c);File root=c.getFilesDir();
        for(String name:new String[]{"pc-peer.json","library.json"})try(java.io.FileOutputStream out=new java.io.FileOutputStream(new File(root,name))){out.write("{}".getBytes(java.nio.charset.StandardCharsets.UTF_8));}
        PhoneDownloadSettings first=new PhoneDownloadSettings(data.context);first.save(first.load());
        String made=TvProfilesActivity.adopt(p,data.context,pc("pc-b","Kids","#7AA7FF",false),"");File kept=new File(ProfileStore.context(c,made).getFilesDir(),"phone-download-settings.enc");assertTrue(kept.exists());
        // erase() is the step delete() ends with. delete() itself also drops the app-wide store kept under the same profile id, which here would be the real app's.
        p.select(made,"");p.erase(ProfileStore.DEFAULT);
        assertFalse("Its library is gone",new File(root,"library.json").exists());assertFalse(new File(root,"phone-download-settings.enc").exists());
        assertTrue("The PC pairing stays",new File(root,"pc-peer.json").exists());assertTrue("The other profile is untouched",kept.exists());
        ProfileStore reopened=new ProfileStore(c);assertEquals("The profile list survives",made,reopened.current());assertEquals(2,reopened.list().length());
    }
    // Removing the profile that is open: the TV moves to the first other profile that needs no PIN, and then the open one can go.
    @Test public void theOpenProfileCanGoOnceTheTvMovesToAnotherOne()throws Exception{
        Context c=isolated();ProfileStore p=new ProfileStore(c);DataStore data=new DataStore(c);String first=p.current();
        assertNull("Alone, there is nowhere to move to",TvProfilesActivity.heir(p,first));
        TvProfilesActivity.adopt(p,data.context,pc("pc-b","Kids","#7AA7FF",true),"1234");
        assertNull("A locked profile is never opened without its PIN",TvProfilesActivity.heir(p,first));
        String free=TvProfilesActivity.adopt(p,data.context,pc("pc-a","Family","#E4C084",false),"");File folder=ProfileStore.context(c,free).getFilesDir();
        assertEquals("The locked one is passed over",free,TvProfilesActivity.heir(p,first).optString("id"));
        // What Remove does on the open profile, without the screen.
        p.select(free,"");String next=TvProfilesActivity.heir(p,free).optString("id");assertEquals(first,next);
        assertThrows("Still open: it stays",IllegalArgumentException.class,()->p.delete(free,true));
        p.select(next,"");p.delete(free,true);
        assertEquals(first,p.current());assertEquals(2,p.list().length());assertFalse(folder.exists());
    }
}
