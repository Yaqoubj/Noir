using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace Noir;

// English is the source language. Arabic replaces exact strings from this table and mirrors the
// library layout; anything not in the table stays English rather than showing a broken mix.
static class Loc
{
    public static bool Arabic { get; private set; }

    public static void Use(string language) => Arabic = language == "ar";

    public static CultureInfo Culture =>
        Arabic ? CultureInfo.GetCultureInfo("ar") : CultureInfo.GetCultureInfo("en-GB");

    public static string T(string english) =>
        Arabic && english.Length > 0 && Ar.TryGetValue(english, out var arabic) ? arabic : english;

    // "3 seasons", "49 min left": numbers stay Western digits, as most Arabic streaming apps show them.
    // Arabic counts: 1 and 2 have their own words, 3–10 take the plural, 11+ the singular accusative.
    public static string Count(
        int n,
        string one,
        string many,
        string arOne,
        string arTwo,
        string arFew,
        string arMany
    ) =>
        !Arabic ? (n == 1 ? "1 " + one : n + " " + many)
        : n == 1 ? arOne
        : n == 2 ? arTwo
        : n is >= 3 and <= 10 ? n + " " + arFew
        : n + " " + arMany;

    public static string MinutesLeft(int minutes) => Arabic ? $"متبقٍ {minutes} د" : $"{minutes} min left";

    public static string Runtime(double seconds) =>
        seconds < 3600 ? (Arabic ? $"{(int)(seconds / 60)} د" : $"{(int)(seconds / 60)}m")
        : Arabic ? $"{(int)(seconds / 3600)} س {(int)(seconds % 3600 / 60)} د"
        : $"{(int)(seconds / 3600)}h {(int)(seconds % 3600 / 60)}m";

    public static bool Latin(string text) => text.Length > 0 && !text.Any(c => c >= '؀' && c <= 'ۿ');

    static readonly Dictionary<string, string> Ar = new()
    {
        ["Stremio didn't answer. Try again shortly."] = "لم يستجب Stremio. حاول مجددًا بعد قليل.",
        ["Stremio needs to be connected again."] = "يجب إعادة ربط Stremio.",
        ["Couldn't reach Stremio. Try again shortly."] = "تعذر الوصول إلى Stremio. حاول مجددًا بعد قليل.",
        ["Add your TorBox or Real-Debrid key first."] = "أضف مفتاح TorBox أو Real-Debrid أولًا.",
        ["This key can't be used with this source."] = "لا يمكن استخدام هذا المفتاح مع هذا المصدر.",
        ["MediaFusion didn't accept your TorBox key."] = "لم يقبل MediaFusion مفتاح TorBox.",
        ["MediaFusion didn't accept your Real-Debrid key."] = "لم يقبل MediaFusion مفتاح Real-Debrid.",
        ["MediaFusion didn't answer. Try again shortly."] = "لم يستجب MediaFusion. حاول مجددًا بعد قليل.",
        ["Couldn't reach MediaFusion. Try again shortly."] = "تعذر الوصول إلى MediaFusion. حاول مجددًا بعد قليل.",
        ["Downloads are starting. Try again shortly."] = "التنزيلات قيد التشغيل. حاول مجددًا بعد قليل.",
        [
            "The profile list could not be read. It was left untouched at {0}. Profile changes will not be saved until it is fixed or removed."
        ] =
            "تعذرت قراءة قائمة الملفات الشخصية. تُركت دون تغيير في {0}. لن تُحفظ تغييرات الملفات الشخصية حتى يتم إصلاح الملف أو إزالته.",
        ["Size"] = "الحجم",
        ["Free default"] = "المصدر المجاني الافتراضي",
        ["Check"] = "تحقق",
        ["Stremio addon"] = "إضافة Stremio",
        ["Stremio addon link"] = "رابط إضافة Stremio",
        ["Subtitle site API key"] = "مفتاح API لموقع الترجمة",
        ["Username · optional"] = "اسم المستخدم · اختياري",
        ["Password · optional"] = "كلمة المرور · اختيارية",
        ["Authorization · optional"] = "التفويض · اختياري",
        ["Get a free key"] = "احصل على مفتاح مجاني",
        ["Your Wyzie key stays on this device unless you share settings with your phone."] =
            "يبقى مفتاح Wyzie على هذا الجهاز ما لم تشارك الإعدادات مع هاتفك.",
        ["Checking subtitle source…"] = "جارٍ التحقق من مصدر الترجمة…",
        ["works"] = "يعمل",
        ["key rejected"] = "تم رفض المفتاح",
        ["daily limit reached"] = "تم بلوغ الحد اليومي",
        ["temporarily unavailable"] = "غير متاح مؤقتًا",
        ["resets"] = "يتجدد في",
        ["no Arabic subtitles found"] = "لم يتم العثور على ترجمة عربية",
        ["no English subtitles found"] = "لم يتم العثور على ترجمة إنجليزية",
        ["Choose a subtitle source."] = "اختر مصدر ترجمة.",
        ["Enter the subtitle site API key."] = "أدخل مفتاح API لموقع الترجمة.",
        ["Enter both subtitle username and password, or leave both empty."] =
            "أدخل اسم المستخدم وكلمة المرور للترجمة معًا، أو اتركهما فارغين.",
        ["Subtitle credentials contain invalid characters."] = "تحتوي بيانات دخول الترجمة على أحرف غير صالحة.",
        ["This also shares your subtitle addon link and its authorization."] =
            "تتم أيضًا مشاركة رابط إضافة الترجمة والتفويض الخاص بها.",
        ["This also shares this subtitle site's API key and optional login."] =
            "تتم أيضًا مشاركة مفتاح API لموقع الترجمة هذا وبيانات الدخول الاختيارية.",
        ["Compact"] = "مضغوط",
        ["Comfortable"] = "مريح",
        ["Compact fits more on screen. Comfortable gives everything more room. Applies only to this device."] =
            "يعرض الحجم المضغوط المزيد على الشاشة، ويمنح الحجم المريح العناصر مساحة أوسع. يسري على هذا الجهاز فقط.",
        ["Stremio subtitle addon link · optional"] = "رابط إضافة ترجمة Stremio · اختياري",
        ["Use only this source"] = "استخدم هذا المصدر فقط",
        ["Checking subtitle addon…"] = "جارٍ التحقق من إضافة الترجمة…",
        ["Subtitle source changed. Check again."] = "تغير مصدر الترجمة. تحقق مجددًا.",
        ["Default subtitle source"] = "مصدر الترجمة الافتراضي",
        ["Connected:"] = "متصل:",
        ["Check link"] = "تحقق من الرابط",
        ["Save subtitle source"] = "حفظ مصدر الترجمة",
        ["Subtitle source saved securely."] = "تم حفظ مصدر الترجمة بأمان.",
        ["Couldn't save subtitle source."] = "تعذر حفظ مصدر الترجمة.",
        ["Paste an HTTPS Stremio subtitle addon link without credentials or a custom port."] =
            "الصق رابط HTTPS لإضافة ترجمة Stremio دون بيانات دخول أو منفذ مخصص.",
        ["Paste a subtitle addon link first."] = "الصق رابط إضافة الترجمة أولًا.",
        ["This addon does not provide subtitles."] = "هذه الإضافة لا توفر ترجمة.",
        ["Subtitle addon manifest is too large."] = "ملف تعريف إضافة الترجمة كبير جدًا.",
        ["Couldn't check the subtitle addon. Check the link and connection."] =
            "تعذر التحقق من إضافة الترجمة. تحقق من الرابط والاتصال.",
        ["The subtitle addon returned an invalid manifest."] = "أعادت إضافة الترجمة ملف تعريف غير صالح.",
        ["Subtitle addon check timed out. Try again."] = "انتهت مهلة التحقق من إضافة الترجمة. حاول مجددًا.",
        ["Subtitle addon"] = "إضافة ترجمة",
        ["Subtitle source"] = "مصدر الترجمة",
        // Navigation and frame
        ["Home"] = "الرئيسية",
        ["Discover"] = "اكتشف",
        ["Shows"] = "مسلسلات",
        ["Movies"] = "أفلام",
        ["My List"] = "قائمتي",
        ["History"] = "السجل",
        ["Upcoming"] = "التقويم",
        ["Downloads"] = "التنزيلات",
        ["Settings"] = "الإعدادات",
        ["Scan library for new files"] = "البحث عن ملفات جديدة",
        ["Show or hide labels"] = "إظهار القائمة أو إخفاؤها",
        ["Search movies & shows"] = "ابحث عن أفلام ومسلسلات",
        ["Search your library"] = "ابحث في مكتبتك",
        ["Search new movies & shows"] = "ابحث عن أفلام ومسلسلات جديدة",
        ["Find new movies and shows online"] = "ابحث عن أفلام ومسلسلات جديدة على الإنترنت",
        ["Language"] = "اللغة",
        ["Phone paired"] = "الهاتف متصل",
        ["Tracker"] = "المتتبع",
        ["Your library"] = "مكتبتك",
        ["YOUR LIBRARY"] = "مكتبتك",
        ["SEARCH"] = "بحث",
        ["FIND YOUR NEXT WATCH"] = "اعثر على مشاهدتك التالية",
        ["SAVED TO YOUR PC"] = "محفوظ على جهازك",
        ["PREFERENCES"] = "التفضيلات",
        ["YOUR VIEWING LIFE"] = "مسيرتك في المشاهدة",
        ["SAVED FOR LATER"] = "محفوظ لوقت لاحق",
        ["Your evening, queued."] = "أمسيتك، جاهزة.",
        ["Rate show"] = "قيّم المسلسل",
        ["Rate"] = "قيّم",
        ["Stream"] = "بث",
        ["Download"] = "تنزيل",
        ["Mark watched"] = "تسجيل المشاهدة",
        ["Watched"] = "شوهد",
        ["Season watched"] = "الموسم مشاهد",
        ["Mark season watched"] = "تسجيل مشاهدة الموسم",
        ["Mark show watched"] = "تسجيل مشاهدة المسلسل",
        ["Watched up to…"] = "شوهد حتى…",
        ["Start over"] = "من البداية",
        ["Series"] = "مسلسل",
        ["Undo"] = "تراجع",
        ["[[play]]   Resume stream"] = "[[play]]   استئناف البث",
        ["[[info]]   Explore"] = "[[info]]   استكشف",
        ["MOVIE"] = "فيلم",
        ["SERIES"] = "مسلسل",
        ["SPOTLIGHT · MOVIE"] = "الأبرز · فيلم",
        ["SPOTLIGHT · SERIES"] = "الأبرز · مسلسل",
        ["ON YOUR PC"] = "على جهازك",
        ["IN MY LIST"] = "في قائمتي",
        ["IN LIBRARY"] = "في المكتبة",
        // Hero
        ["CONTINUE WATCHING"] = "متابعة المشاهدة",
        ["UP NEXT"] = "التالي",
        ["TONIGHT'S PICK"] = "اختيار الليلة",
        ["YOU JUST WATCHED"] = "شاهدته للتو",
        ["YOU FINISHED THIS SHOW"] = "أنهيت هذا المسلسل",
        ["UP NEXT · NOT ON THIS PC"] = "التالي · ليس على جهازك بعد",
        ["[[play]]   Play"] = "[[play]]   تشغيل",
        ["[[play]]   Resume"] = "[[play]]   استئناف",
        ["[[info]]   More info"] = "[[info]]   مزيد من المعلومات",
        ["[[sync]]   Start over"] = "[[sync]]   من البداية",
        ["[[download]]  Get it on this PC"] = "[[download]]  نزّله على جهازك",
        ["Downloading…"] = "جارٍ التنزيل…",
        ["[[star-filled]]  Rate it"] = "[[star-filled]]  قيّمه",
        ["[[star-filled]]  Your rating"] = "[[star-filled]]  تقييمك",
        ["[[sync]]  Watch again"] = "[[sync]]  شاهده مجددًا",
        ["Add to My List"] = "إضافة إلى قائمتي",
        ["In My List"] = "في قائمتي",
        ["[[plus]]  Add to My List"] = "[[plus]]  إضافة إلى قائمتي",
        ["[[check]]  In My List"] = "[[check]]  في قائمتي",
        ["Rate & note"] = "التقييم والملاحظة",
        ["Reviews & comments"] = "المراجعات والتعليقات",
        ["In My List · click to remove"] = "في قائمتي · انقر للإزالة",
        ["Year"] = "السنة",
        ["Runtime"] = "مدة العرض",
        ["More info"] = "مزيد من المعلومات",
        // Home rows
        ["Continue watching"] = "متابعة المشاهدة",
        ["Resume where you stopped or play the next episode."] = "تابع من حيث توقفت أو شغّل الحلقة التالية.",
        ["Resume, play the next episode, or get it on this PC in one click."] =
            "استأنف، أو شغّل الحلقة التالية، أو نزّلها على جهازك بنقرة واحدة.",
        ["Start a movie or episode. It will appear here when you return."] =
            "ابدأ فيلمًا أو حلقة وسيظهر هنا عند عودتك.",
        ["Recently watched"] = "شوهد مؤخرًا",
        ["Recently added"] = "أضيف مؤخرًا",
        ["Genres"] = "الأنواع",
        ["Collections"] = "المجموعات",
        ["Because you watched…"] = "لأنك شاهدت…",
        ["Your shows"] = "مسلسلاتك",
        ["Your movies"] = "أفلامك",
        ["Your play queue"] = "قائمة التشغيل",
        ["See all"] = "عرض الكل",
        ["Top 10 this week"] = "أفضل 10 هذا الأسبوع",
        ["Your services"] = "خدماتك",
        ["Connected to Noir. Click one to manage it."] = "متصلة بـ Noir. انقر على أي منها لإدارتها.",
        ["Most popular on Cinemeta right now."] = "الأكثر شيوعًا على Cinemeta الآن.",
        ["Coming up"] = "قريبًا",
        ["Previous"] = "السابق",
        ["More"] = "المزيد",
        ["Remove from Continue watching"] = "إزالة من متابعة المشاهدة",
        ["Up next · Ready to play"] = "التالي · جاهز للتشغيل",
        ["You're caught up"] = "أنت على اطلاع",
        ["NEW EPISODE"] = "حلقة جديدة",
        ["NEW EPISODE SOON"] = "حلقة جديدة قريبًا",
        ["DOWNLOADING"] = "جارٍ التنزيل",
        ["↓  GET IT ON THIS PC"] = "↓  نزّله على جهازك",
        ["Movie"] = "فيلم",
        ["Play"] = "تشغيل",
        ["Details & episodes"] = "التفاصيل والحلقات",
        ["[[check]] Watched"] = "[[check]] شوهد",
        ["Your cinema starts here"] = "سينماك تبدأ من هنا",
        ["Add your movie and show folders in Settings."] = "أضف مجلدات الأفلام والمسلسلات من الإعدادات.",
        ["Add folders"] = "إضافة مجلدات",
        ["No matches"] = "لا نتائج",
        ["Try another title."] = "جرّب عنوانًا آخر.",
        ["Your next watch"] = "مشاهدتك التالية",
        ["Use + My List on any title to keep it here."] = "استخدم + قائمتي على أي عنوان لحفظه هنا.",
        // Filters
        ["All genres"] = "كل الأنواع",
        ["A–Z"] = "أ–ي",
        ["[[plus]] Create collection"] = "[[plus]] إنشاء مجموعة",
        // Tracker tabs
        ["Up next"] = "التالي",
        ["Diary"] = "اليوميات",
        ["Stats"] = "الإحصاءات",
        ["Import"] = "استيراد",
        ["Dropped"] = "متوقف",
        ["Connect Trakt"] = "ربط Trakt",
        ["Connect Serializd"] = "ربط Serializd",
        ["Connect TorBox"] = "ربط TorBox",
        ["Connect Real-Debrid"] = "ربط Real-Debrid",
        ["Connect AIOStreams"] = "ربط AIOStreams",
        ["Sign in again"] = "تسجيل الدخول مجددًا",
        ["Files are organized as Show (Year) / Season 01 / Show (Year) S01E01.mkv."] =
            "تُنظَّم الملفات هكذا: Show (Year) / Season 01 / Show (Year) S01E01.mkv.",
        ["Subtitles come from the release or your subtitle source and stay beside the video for offline use."] =
            "تأتي الترجمات من الإصدار أو من مصدر الترجمة وتبقى بجانب الفيديو للاستخدام دون اتصال.",
        ["Automatic timing runs locally and keeps an original backup."] =
            "يعمل الضبط التلقائي محليًا ويحتفظ بنسخة أصلية.",
        ["Paste the API key (v3) or API Read Access Token from your TMDB account settings, then press Enter."] =
            "الصق مفتاح API (الإصدار 3) أو رمز القراءة من إعدادات حسابك في TMDB ثم اضغط Enter.",
        ["Dismiss"] = "إغلاق",
        // Settings sections
        ["Playback"] = "التشغيل",
        ["Library"] = "المكتبة",
        ["Phone Sync"] = "مزامنة الهاتف",
        ["Community"] = "المجتمع",
        ["Advanced"] = "متقدم",
        ["English"] = "English",
        ["العربية"] = "العربية",
        ["Choose the app language. Arabic mirrors the layout right to left."] =
            "اختر لغة التطبيق. العربية تعكس الواجهة من اليمين إلى اليسار.",
        ["Profile"] = "الملف الشخصي",
        ["Library & folders"] = "المكتبة والمجلدات",
        ["Connections"] = "الاتصالات",
        ["Phone"] = "الهاتف",
        ["Appearance & language"] = "المظهر واللغة",
        ["Backup"] = "النسخ الاحتياطي",
        ["You and how you use Noir"] = "أنت وطريقة استخدامك لـ Noir",
        ["Auto-next, intros, subtitles"] = "التشغيل التلقائي، المقدمات، الترجمة",
        ["Rate, react and keep notes"] = "قيّم وتفاعل واحتفظ بملاحظاتك",
        ["Folders, artwork, organizing"] = "المجلدات، الصور، التنظيم",
        ["Trakt, Nuvio, Stremio, servers"] = "Trakt وNuvio وStremio والخوادم",
        ["Sources, quality, folders"] = "المصادر، الجودة، المجلدات",
        ["Pair and sync Android"] = "اقتران ومزامنة أندرويد",
        ["Language, side rail, spoilers"] = "اللغة، الشريط الجانبي، الحرق",
        ["Back up, restore, export"] = "نسخ احتياطي، استعادة، تصدير",
        ["Background, shortcuts, about"] = "الخلفية، الاختصارات، حول",
        ["Language"] = "اللغة",
        ["Interactive effects"] = "التأثيرات التفاعلية",
        ["Play the next episode after this one ends"] = "تشغيل الحلقة التالية بعد انتهاء هذه الحلقة",
        ["A short countdown starts after the episode finishes. You can cancel it."] = "يبدأ عد تنازلي قصير بعد انتهاء الحلقة. يمكنك إلغاؤه.",
        ["Incognito"] = "الوضع الخفي",
        ["While it is on, what you watch on this PC isn't saved: no place to resume from, no history, no watched mark, and nothing is sent to your phone, TV or history services. Marking, rating and lists you do yourself still work. It covers every profile and stays on until you turn it off."] =
            "ما دام مفعّلًا لا يُحفظ ما تشاهده على هذا الحاسوب: لا موضع للاستئناف، ولا سجل، ولا علامة مشاهدة، ولا يُرسل شيء إلى هاتفك أو تلفزيونك أو خدمات السجل. ما تفعله بنفسك من تعليم وتقييم وقوائم يبقى يعمل. يشمل كل الملفات ويبقى مفعّلًا حتى توقفه.",
        ["Incognito is on. Nothing you watch on this PC is saved until you turn it off."] = "الوضع الخفي مفعّل. لن يُحفظ ما تشاهده على هذا الحاسوب حتى توقفه.",
        ["Incognito is off. What you watch is saved again."] = "الوضع الخفي متوقف. يُحفظ ما تشاهده من جديد.",
        ["Couldn't change Incognito. Check library storage."] = "تعذر تغيير الوضع الخفي. تحقق من تخزين المكتبة.",
        ["Incognito is on: what you watch on this PC isn't saved. Click to open the setting."] = "الوضع الخفي مفعّل: لا يُحفظ ما تشاهده على هذا الحاسوب. انقر لفتح الإعداد.",
        ["Posters lean toward the pointer, and tiles glow under it. Off when Windows animations are off."] =
            "تميل الملصقات نحو المؤشر وتتوهج البلاطات تحته. تتوقف عند إيقاف رسوم Windows المتحركة.",
        ["Side rail"] = "الشريط الجانبي",
        ["Automatic"] = "تلقائي",
        ["Labels"] = "مع الأسماء",
        ["Icons only"] = "أيقونات فقط",
        ["Spoilers"] = "الحرق",
        ["Labels beside the icons, or icons only. Automatic folds to icons in narrow windows."] =
            "أسماء بجانب الأيقونات أو أيقونات فقط. الوضع التلقائي يكتفي بالأيقونات في النوافذ الضيقة.",
        ["Hide descriptions of episodes I haven't finished"] = "إخفاء أوصاف الحلقات التي لم أكملها",
        ["titles"] = "عنوان",
        ["watched"] = "مشاهدة",
        ["Tracker only"] = "المتابعة فقط",
        ["Library & tracker"] = "المكتبة والمتابعة",
        ["Your stats"] = "إحصاءاتك",
        ["Your diary"] = "يومياتك",
        ["connected"] = "متصل",
        ["waiting to sync"] = "بانتظار المزامنة",
        ["everything is up to date"] = "كل شيء محدّث",
        ["[[sync]]  Sync everything now"] = "[[sync]]  زامن الكل الآن",
        ["Waiting to sync"] = "بانتظار المزامنة",
        ["Sync your watches"] = "زامن مشاهداتك",
        ["Kept in step automatically while Noir runs. Undo any import from Backup."] =
            "تبقى متطابقة تلقائيًا أثناء تشغيل Noir. يمكنك التراجع عن أي استيراد من النسخ الاحتياطي.",
        ["Media servers"] = "خوادم الوسائط",
        ["Download original files and import what you've watched. Read-only: nothing on the server changes."] =
            "نزّل الملفات الأصلية واستورد ما شاهدته. للقراءة فقط: لا يتغير شيء على الخادم.",
        ["Import history"] = "استيراد السجل",
        [
            "Bring in what you watched elsewhere. You review everything before it's added, and re-importing never duplicates."
        ] = "أحضر ما شاهدته في مكان آخر. تراجع كل شيء قبل إضافته، وإعادة الاستيراد لا تكرر شيئًا.",
        ["Downloads & discovery"] = "التنزيلات والاكتشاف",
        ["Where Noir finds releases, and what powers recommendations."] =
            "من أين يجد Noir الإصدارات، وما الذي يشغّل الاقتراحات.",
        ["Connected"] = "متصل",
        ["Not connected"] = "غير متصل",
        ["Off"] = "متوقف",
        ["Sending"] = "يرسل",
        ["confirmed"] = "مؤكد",
        ["last"] = "آخرها",
        ["checked"] = "فُحص",
        ["not checked yet"] = "لم يُفحص بعد",
        ["in use for downloads"] = "مستخدم للتنزيلات",
        ["Sign in"] = "تسجيل الدخول",
        ["Sync now"] = "زامن الآن",
        ["Send earlier history"] = "أرسل السجل السابق",
        ["Import Trakt export…"] = "استيراد ملف Trakt…",
        ["Review & import"] = "مراجعة واستيراد",
        ["Disconnect"] = "قطع الاتصال",
        ["Connect Stremio"] = "ربط Stremio",
        ["Connect Nuvio"] = "ربط Nuvio",
        ["Switch profile"] = "تبديل الملف",
        ["Import watched"] = "استيراد المشاهَد",
        ["Test"] = "اختبار",
        ["Remove"] = "إزالة",
        ["Manage"] = "إدارة",
        ["Set up"] = "إعداد",
        ["Choose file…"] = "اختيار ملف…",
        ["Add a media server"] = "إضافة خادم وسائط",
        ["Add Jellyfin / Emby"] = "إضافة Jellyfin / Emby",
        ["Connect Plex"] = "ربط Plex",
        ["waiting"] = "بالانتظار",
        ["tries"] = "محاولات",
        ["and"] = "و",
        ["Don't send this one"] = "لا ترسل هذا",
        ["Check Stremio automatically"] = "افحص Stremio تلقائيًا",
        ["Check Nuvio automatically"] = "افحص Nuvio تلقائيًا",
        ["Mark my Noir watches in Nuvio"] = "سجّل مشاهداتي في Nuvio",
        ["Stream in Nuvio"] = "شاهد في Nuvio",
        ["[[play]]  Stream in Nuvio"] = "[[play]]  شاهد في Nuvio",
        ["[[play]]  Stream in Stremio"] = "[[play]]  شاهد في Stremio",
        ["Open in Nuvio on your phone"] = "افتح في Nuvio على هاتفك",
        ["Get Nuvio"] = "احصل على Nuvio",
        ["Close"] = "إغلاق",
        [
            "Scan with your phone's camera to open this title in Nuvio. Install Nuvio Desktop to open titles on this PC directly."
        ] =
            "امسح الرمز بكاميرا هاتفك لفتح هذا العنوان في Nuvio. ثبّت Nuvio لسطح المكتب لفتح العناوين على هذا الجهاز مباشرة.",
        ["Fix match"] = "تصحيح المطابقة",
        ["Refresh information"] = "تحديث المعلومات",
        ["Retry now"] = "أعد المحاولة الآن",
        ["reasons"] = "أسباب",
        ["retrying"] = "إعادة المحاولة",
        ["Open on "] = "افتح على ",
        ["Correct match / episode numbers"] = "تصحيح المطابقة / أرقام الحلقات",
        ["Mark my watches on "] = "سجّل مشاهداتي على ",
        ["Syncing everything…"] = "جارٍ مزامنة الكل…",
        // Library grid and Discover
        ["Sort"] = "الترتيب",
        ["Genre"] = "النوع",
        ["Watching"] = "أشاهده",
        ["Not started"] = "لم يبدأ",
        ["Finished"] = "انتهى",
        ["On this PC"] = "على هذا الجهاز",
        ["Everything"] = "الكل",
        ["of"] = "من",
        ["Jump to"] = "انتقل إلى",
        ["Show more"] = "عرض المزيد",
        ["remaining"] = "متبقية",
        ["episodes"] = "حلقة",
        ["Not on this PC"] = "ليس على هذا الحاسوب",
        ["Resume"] = "استئناف",
        ["Clear filters"] = "مسح الفلاتر",
        ["Nothing matches"] = "لا شيء مطابق",
        ["Try another filter."] = "جرّب فلترًا آخر.",
        ["popular now"] = "الرائج الآن",
        ["popular movies"] = "أفلام رائجة",
        ["popular shows"] = "مسلسلات رائجة",
        ["Popular shows"] = "مسلسلات رائجة",
        ["Popular movies"] = "أفلام رائجة",
        ["Already in your library"] = "موجود في مكتبتك",
        ["All"] = "الكل",
        ["TV shows"] = "مسلسلات",
        // Profiles
        ["Profiles"] = "الملفات الشخصية",
        ["Who's watching?"] = "من يشاهد؟",
        ["Watching now"] = "يشاهد الآن",
        ["Switch to"] = "التبديل إلى",
        ["[[plus]] Add profile"] = "[[plus]] إضافة ملف",
        ["Switch"] = "تبديل",
        ["Edit"] = "تعديل",
        ["Delete…"] = "حذف…",
        ["Delete"] = "حذف",
        ["New profile"] = "ملف جديد",
        ["Starts empty"] = "يبدأ فارغًا",
        ["Name"] = "الاسم",
        ["Create"] = "إنشاء",
        ["Cancel"] = "إلغاء",
        ["Save"] = "حفظ",
        ["Remove PIN"] = "إزالة الرمز",
        ["Unlock"] = "فتح",
        ["Switch profile"] = "تبديل الملف",
        ["Ask who's watching when Noir starts"] = "اسأل من يشاهد عند تشغيل Noir",
        ["last used"] = "آخر استخدام",
        ["Not used yet"] = "لم يُستخدم بعد",
        ["Enter the PIN for"] = "أدخل رمز",
        ["That PIN isn't right."] = "الرمز غير صحيح.",
        ["Profile saved."] = "تم حفظ الملف.",
        ["Profile created. Switch to it whenever you like."] = "تم إنشاء الملف. بدّل إليه متى شئت.",
        ["Give the profile a name."] = "أعطِ الملف اسمًا.",
        [
            "Each profile is completely separate: its own library folders, history, settings, downloads and connections. Only one runs at a time."
        ] = "كل ملف منفصل تمامًا: مجلداته وسجله وإعداداته وتنزيلاته واتصالاته. يعمل ملف واحد فقط في كل مرة.",
        // Streaming
        ["[[play]]   Stream"] = "[[play]]   بث",
        ["[[play]]   Resume stream"] = "[[play]]   استئناف البث",
        ["[[download]]  Download"] = "[[download]]  تنزيل",
        ["[[play]] Stream"] = "[[play]] بث",
        ["▶  STREAM"] = "▶  بث",
        ["[[play]]  Stream"] = "[[play]]  بث",
        ["[[play]]   Stream"] = "[[play]]   بث",
        ["[[download]]   Download"] = "[[download]]   تنزيل",
        ["Stream now"] = "بث الآن",
        ["Choose a stream…"] = "اختر بثًا…",
        ["Choose a stream"] = "اختر بثًا",
        ["[[play]] Stream next"] = "[[play]] بث التالي",
        ["Download to this PC"] = "تنزيل على هذا الجهاز",
        ["Export"] = "تصدير",
        ["How you use Noir"] = "كيف تستخدم Noir",
        ["Running in the background"] = "التشغيل في الخلفية",
        ["Keyboard shortcuts"] = "اختصارات لوحة المفاتيح",
        // Genres (Cinemeta / TVmaze names)
        ["Action"] = "أكشن",
        ["Adventure"] = "مغامرة",
        ["Animation"] = "رسوم متحركة",
        ["Anime"] = "أنمي",
        ["Biography"] = "سيرة ذاتية",
        ["Comedy"] = "كوميديا",
        ["Crime"] = "جريمة",
        ["Documentary"] = "وثائقي",
        ["Drama"] = "دراما",
        ["Family"] = "عائلي",
        ["Fantasy"] = "فانتازيا",
        ["Horror"] = "رعب",
        ["Music"] = "موسيقى",
        ["Musical"] = "موسيقي",
        ["Mystery"] = "غموض",
        ["Romance"] = "رومانسي",
        ["Sci-Fi"] = "خيال علمي",
        ["Science-Fiction"] = "خيال علمي",
        ["Sport"] = "رياضة",
        ["Sports"] = "رياضة",
        ["Thriller"] = "إثارة",
        ["War"] = "حرب",
        ["Western"] = "غربي",
        ["Espionage"] = "تجسس",
        ["Legal"] = "قانوني",
        ["Medical"] = "طبي",
        ["Supernatural"] = "خارق للطبيعة",
        ["Reality-TV"] = "تلفزيون الواقع",
        ["Talk-Show"] = "برامج حوارية",
        ["Game-Show"] = "برامج مسابقات",
        ["Short"] = "قصير",
        ["Film-Noir"] = "فيلم نوار",
        ["Link with a code at nuvio.tv/link. Noir pulls Nuvio's watches and marks yours watched in Nuvio."] =
            "اربط برمز عبر nuvio.tv/link. يسحب Noir مشاهدات Nuvio ويعلّم مشاهداتك في Nuvio.",
        ["Each movie or episode you finish or check off is marked watched on trakt.tv, through your website sign-in."] =
            "يُعلَّم كل فيلم أو حلقة تنهيها أو تعلّمها كمُشاهَدة على trakt.tv عبر تسجيل دخولك إلى الموقع.",
        ["Each episode you finish or check off is marked watched on Serializd (TV only)."] =
            "تُعلَّم كل حلقة تنهيها أو تعلّمها كمُشاهَدة على Serializd (للمسلسلات فقط).",
        ["Details"] = "التفاصيل",
        ["Auto-next, subtitles, after watching"] = "التشغيل التلقائي، الترجمة، بعد المشاهدة",
        ["The website could not load."] = "تعذر تحميل الموقع.",
        ["The website could not load. Noir will retry later."] = "تعذر تحميل الموقع. سيعيد Noir المحاولة لاحقًا.",
        ["The website's security check wasn't completed."] = "لم يكتمل الفحص الأمني للموقع.",
        [
            "Your website session has expired. Sign in once under Reviews & comments; Noir resumes syncing automatically."
        ] = "انتهت جلسة الموقع. سجّل الدخول مرة واحدة ضمن المراجعات والتعليقات؛ يستأنف Noir المزامنة تلقائيًا.",
        ["The website's watched controls are unavailable. Noir will retry automatically."] =
            "أزرار المشاهدة في الموقع غير متاحة. سيعيد Noir المحاولة تلقائيًا.",
        ["The watched control changed. Noir will retry later."] = "تغيّر زر المشاهدة. سيعيد Noir المحاولة لاحقًا.",
        ["Trakt's watched-date control is unavailable. Noir will retry automatically."] =
            "حقل تاريخ المشاهدة في Trakt غير متاح. سيعيد Noir المحاولة تلقائيًا.",
        ["The website hasn't confirmed the watched mark. Noir will recheck later."] =
            "لم يؤكد الموقع علامة المشاهدة. سيعيد Noir الفحص لاحقًا.",
        ["Website unavailable. Noir will retry later."] = "الموقع غير متاح. سيعيد Noir المحاولة لاحقًا.",
        ["Waiting its turn: the site is sent a limited number of marks per hour and day."] =
            "بانتظار دوره: يستقبل الموقع عددًا محدودًا من العلامات في الساعة واليوم.",
        ["Waiting for a verified title ID. Refresh information in Settings."] =
            "بانتظار معرّف عنوان موثّق. حدّث المعلومات من الإعدادات.",
        [
            "Two-way: Nuvio's watches come into Noir every few hours, and what you finish or check off in Noir is marked watched in Nuvio."
        ] = "باتجاهين: تصل مشاهدات Nuvio إلى Noir كل بضع ساعات، وما تنهيه أو تعلّمه في Noir يُعلَّم كمُشاهَد في Nuvio.",
        ["Link with a code — no password. Watches flow both ways."] =
            "اربط برمز بلا كلمة مرور. تنتقل المشاهدات في الاتجاهين.",
        ["New watches in Stremio come into Noir every few hours. Stremio can't receive watches from other apps."] =
            "تصل المشاهدات الجديدة في Stremio إلى Noir كل بضع ساعات. ولا يستقبل Stremio مشاهدات من تطبيقات أخرى.",
    };
}

public partial class MainWindow
{
    static string T(string english) => Loc.T(english);

    // Latin-only lines (episode labels, English summaries) keep their own word order in an Arabic
    // layout and still sit on the right edge.
    static TextBlock Bidi(TextBlock text)
    {
        if (Loc.Arabic && Loc.Latin(text.Text))
        {
            text.FlowDirection = FlowDirection.LeftToRight;
            text.TextAlignment = TextAlignment.Right;
        }
        return text;
    }

    // Applies the saved language: mirrors the library (the player keeps its own layout) and rebuilds the frame text.
    void ApplyLanguage()
    {
        Loc.Use(store.State.Language);
        LibraryRoot.FlowDirection = Loc.Arabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        LibraryRoot.Language = System.Windows.Markup.XmlLanguage.GetLanguage(Loc.Arabic ? "ar" : "en-GB");
        // Western digits everywhere, matching the numbers that come from titles and services.
        System.Windows.Media.NumberSubstitution.SetSubstitution(
            LibraryRoot,
            System.Windows.Media.NumberSubstitutionMethod.European
        );
        ScanNav.ToolTip = T("Scan library for new files");
        RailToggle.ToolTip = T("Show or hide labels");
        RailLogo.ToolTip = T("Home");
        HelpNav.ToolTip = T("Shortcuts & tips (?)", "الاختصارات والنصائح (?)");
        BuildSideRail();
    }

    void SetLanguage(string language)
    {
        if (store.State.Language == language)
            return;
        store.State.Language = language;
        store.Save();
        ApplyLanguage();
        renderedContext = "";
        Render();
    }
}
