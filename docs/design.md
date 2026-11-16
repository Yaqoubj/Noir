# Noir design rules

One page for anyone changing a screen on PC, phone or TV. The look (dark surfaces, gold accent, the Home hero, the rows, the player layout) is settled; these rules are about naming, weight and repetition.

## Principles
1. **One name per thing**, everywhere, in both languages. Use the vocabulary below; never invent a synonym.
2. **One gold action** per page header or per card. Everything else is quiet.
3. **Content before controls.** What a page is about is visible without scrolling at 1320×844 on PC.
4. **Nothing twice on one screen.** No destination both in the sidebar and in a tab row; no value drawn twice (bar and ring); no line that repeats a switch's state.
5. **One drawn icon set** on PC, phone and TV. No text characters (◉ ▶ ⌂ ≡ ↓ …) as icons.
6. **Empty takes no space.** A feature with nothing to show is not drawn.
7. **Settings apply as you change them.** No Save buttons; text fields save on Enter or on leaving the field and show a small "Saved" tick.

When a screen breaks a rule, prefer, in this order: remove, merge, rename, reorder, reweight. Adding a control or a screen is a feature, not a fix. Decisions are logged in `work/sharpen-round/ui-decisions.md` (U-numbers).

## Home
Noir is a downloader, an organizer, a streamer and a library, and Home has to show all four, not only the library.
- **Status strip** under the hero: one quiet tile per thing Noir is doing or has waiting (downloads, a website that stopped syncing, the next episode airing, files to tidy, free space). A tile with nothing to say is not drawn; each opens the place where you act on it. "Edit Home" sits at its end.
- **Your own rows first** by default: Continue watching, play queue, My List, Keep ready, Recently added, Coming up; then Top 10 and discovery; then smart rows, genres and the library. A saved layout keeps its own order.
- **No thin or repeated rows.** A row Noir fills by itself needs 3 titles (4 for a genre row). A discovery row shows titles not yet on the page before repeating one.
- **A title that is not on this PC** offers Stream now and Download where you meet it (the hero, the poster's hover actions), not only in the right-click menu.

## Downloads
- **Three tab cards**, one per job of the page: Queue (downloader), On this PC (organizer), Keep ready (automatic). Each card carries its own live line, so the numbers show whichever tab is open.
- **Tools are buttons, not menu items.** Organize files and Free up space sit on the On this PC toolbar; Clear finished shows on Queue while there is something to clear; Automatic rules opens from Keep ready.
- **Rows carry artwork**: a show's poster on its row, a film mark on the Movies group.

## History
- **The header carries the page's facts**: totals, weekly goal and where watches are synced sit in one line under the title, on every tab. Nothing that summarises the page goes below its content.
- **Import and Export are a pair** of header buttons; the three-dot menu holds the occasional tools (year story, compare taste, calendar file, shortcuts).

## Discover
- **A title you have just met can be acted on where it stands**: the spotlight and every poster's hover actions offer Stream, Download and My List; the preview panel has its actions right under the synopsis.
- **Discover shows what you do not have.** Titles already in the library keep their badge in the rows; there is no row of them.

## Phone
The phone follows the same four roles and the same decisions as the PC pages above; what changes is the shape.
- **Home**: the status strip is one sideways row of tiles under the hero (streaming setup while it is missing, downloads, the next episode, free space, Edit Home). The default row order is the PC's: your own rows first. Tile size (Small, Medium, Large) is in Edit Home. Keep ready is a row of artwork cards.
- **Downloads**: three tab cards across the top (Queue, On this phone, Keep ready), each with its live number; one part of the page shows at a time. The PC's queue and the download settings are two links under the tabs. There is no separate "Offline videos" page in the flow: it is the On this phone tab.
- **No hover on a phone**: the actions a PC poster shows on hover live in the title's sheet, with drawn icons, and one gold action pinned at the bottom.
- **One gold action per screen.** A title page has one gold Stream button; saving and downloading are quiet buttons; an episode row carries a stream icon and a download icon instead of full-width buttons. A download asks "this phone or your PC" only when a PC is paired.
- **History**: the viewing life (episodes, movies, hours) is one line under the heading and opens Stats. One "Import & export" chip opens the import, export and backup page.

## Vocabulary
| Thing | English | Arabic | Not |
|---|---|---|---|
| The next episode of a show you are watching (History tab and its section title, Home hero label, player card) | Up next | التالي | Watch next, Next |
| The Home row of things you started | Continue watching | متابعة المشاهدة | Continue Watching (capital W) |
| A title you track but have no file for, on PC | Not on this PC | ليس على هذا الحاسوب | Not on PC, Not on this PC yet, File unavailable, History kept |
| The same on the phone | Not on this phone | ليس على هذا الهاتف | Not on phone, File unavailable |
| Record one watch | Log | تسجيل المشاهدة | Add history, Add |
| Bring history from another service or file | Import | استيراد | Add history, Import history (as a button label) |
| The feature that keeps your next episodes downloaded (PC, phone, TV; the block, the sheet, the Settings group, the Home shelf button) | Keep ready | إبقاء الحلقات جاهزة | Noir Ready, Preparation centre, Ready downloads |
| Pause or resume it | Pause keep ready / Resume keep ready | إيقاف إبقاء الحلقات جاهزة مؤقتًا / استئناف إبقاء الحلقات جاهزة | Pause preparation, Resume preparation |
| Its storage limit | Keep ready budget | ميزانية إبقاء الحلقات جاهزة | Preparation budget |
| Its states | Keep ready paused / Keep ready budget reached / Keep ready check | إبقاء الحلقات جاهزة متوقف مؤقتًا / تم بلوغ ميزانية إبقاء الحلقات جاهزة / فحص إبقاء الحلقات جاهزة | Preparation paused, Preparation budget reached |
| A file Keep ready downloaded | Kept ready | محفوظ جاهزًا | Managed by Noir Ready |
| The list of what Keep ready did | Activity | النشاط | Why, Why log, Why · recent preparation activity |
| One button per state on a Keep ready file | Pin (normal), Unpin (pinned), Keep this file (scheduled for removal; pins it and cancels the removal) | تثبيت، إلغاء التثبيت، الاحتفاظ بهذا الملف | Pin file, Keep file, Cancel removal |

Sentence case for every label ("Continue watching", not "Continue Watching"). Counts use the count helpers (`Loc.Count` on PC, `Loc.f` plurals on the phone), never "1 ratings".

## Buttons
| Role | Look | Use |
|---|---|---|
| Primary | Gold fill `#E4C084`, dark text `#16120C` | The one main action of a header or card (Play, Stream, Download, Connect, Sync everything now). |
| Quiet | Surface `#1A1A1D`, 1 px edge `#33FFFFFF`, text `#F4F1EB` | Every other action. |
| Text | No fill, text `#C7C2BC`, gold on hover/focus | Links inside text, "See all", "More". |
| Choice | Pill: gold fill when chosen, `#222225` with text `#C7C2BC` otherwise, 8 px between pills (`PillOption` in `Noir/DesignSystem.cs`) | Pick one of a few: tabs, filters, Compact / Comfortable. Never joined rectangles. |
| Danger | Quiet look with text `#E5736B`; filled only inside the confirm step | Remove, delete, sign out. |

Surfaces `#0B0B0D` / `#141416` / `#161618` / `#1A1A1D`; edges `#26FFFFFF`–`#33FFFFFF`; text `#F4F1EB` / `#C7C2BC` / `#9F9A93`; radii 10–16 px. Every control has an accessible name and keyboard (PC) or D-pad focus (TV).

## Icons
- PC icons are stroked path geometry on a 24×24 grid (`Icon(geometry,size,color)` in `Noir/Shell.cs`, stroke 1.7, round joins and caps). New icons are added there as named constants.
- Android and TV use the same paths as vector drawables, so an icon looks the same on every device.
- A text character is never an icon. Arrows inside running text are fine.

## Motion
- PC pointer effects are meant to be seen without looking for them: poster cards lean up to 8 degrees toward the pointer with a clear light that follows it and lift to 1.045; Home status tiles and Downloads tab cards glow gold under the pointer; the Downloads tab selection is an outline that slides to the new tab in about 220 ms.
- They are render-only (transforms, opacity, brush centres), run only while the pointer is over the element, and never cause layout. Code is in `Noir/Interactive.cs`.
- They are off when Settings > Appearance > "Interactive effects" is off, or when Windows animations are off (`SystemParameters.ClientAreaAnimation`).
- Second batch: the gold hero and title-page buttons are pulled up to 10 px toward the pointer once it is within 40 px of them and spring back when it leaves (`Interactive.Magnet`); the side rail's icon under the pointer grows to 1.30 and its neighbours to 1.12 (`Interactive.Magnify`; the gold marker beside the active page already slides on its own, in `Shell.cs`).
- Numbers count up from 0 in about 900 ms (ease-out) when a page first shows them (History's totals line and the Stats tab figures, `Interactive.CountDigits`). Only the digits move; the final text is set exactly as it is with effects off, and it does not count again for the same text or within 3 seconds of the last count.
- Feedback where an action happens: adding to My List pops the redrawn button's icon (1, 1.45, 1 in 260 ms) and gives the rail's My List icon one gold pulse; queueing a download pulses the rail's Downloads icon and the top bar's; checking off an Up next episode or a shows-grid circle pops its check mark (`Interactive.Mark`/`PopIfMarked`, `Pop`, `Pulse`).
- Third batch: the Home hero and Discover spotlight backdrop shift up to 14 px against the pointer and ease back on leave, drawn about 1.04 larger so no edge shows (`Interactive.Parallax`); a light band sweeps once across a gold button on enter, about 600 ms (`Interactive.Shine`); a soft circle grows from the click point on quiet buttons, pills and Downloads tab cards and fades in about 400 ms, without handling the click (`Interactive.Ripple`). Shine and ripple are attached in the shared button factories (`ActionButton`, `DetailTile`, `HeroButton`), and their layers sit in the button templates in `App.xaml`.
- Drag and drop is function, not decoration, so it works with the effects off: a poster dragged onto the rail's My List adds the title, onto Downloads opens its download sheet (a target only when the poster has a Download action); a drag starts after 12 px of movement, so a click that moves a little stays a click. In Edit Home a row's grip drags it to a new place under a gold insertion line, with Continue watching locked first (`PosterDrag.cs`, `HomeLayout.cs`).
- Every new pointer effect must work right-to-left (measure in the element's own coordinates, check in Arabic) and must obey that setting.
- The phone has no pointer, so its effects answer touch (`NoirTouch.java`): cards, chips and buttons shrink to 0.94 on press and spring back; a haptic tick on tab and page changes, a queued download and a watched mark; the selected tab pill slides in Downloads and History; the chosen bottom-bar icon bounces; History, Home status and Stats numbers count up in about 800 ms; the My List icon and a watched check pop; the hero image moves at half the scroll speed; the gold Stream/Play button shines once when its page opens.
- They are off when "Interactive effects" in Make it yours is off, when the system animator scale is 0, and always on TV. Nothing on the phone changes data by a swipe.
