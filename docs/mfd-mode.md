# Cougar MFD mode

Feature branch: `codex/cougar-mfd`, based on `dev0100`.

## What it looks like

Each Cougar frame gets its own page. The left one starts on Navigation, the right
one on the mission, and Home gets you to the rest. The five captions along the
top sit over the frame's top buttons, and BACK, UP, HOME and DOWN over the
bottom ones.

<table>
  <tr>
    <td width="33%" valign="top"><a href="images/mfd-home.png"><img src="images/mfd-home.png" alt="The MFD Home menu"></a><br><b>Home</b> · Live, Travel, Operations, Resources and Pilot (since 1.3.62), one per top button</td>
    <td width="33%" valign="top"><a href="images/mfd-nav.png"><img src="images/mfd-nav.png" alt="The MFD Navigation page"></a><br><b>Navigation</b> · the next stop, where you are and the server. The left frame's default</td>
    <td width="33%" valign="top"><a href="images/mfd-task.png"><img src="images/mfd-task.png" alt="The MFD Mission page"></a><br><b>Mission</b> · the tracked plan's next stop and what to do there. The right frame's default</td>
  </tr>
  <tr>
    <td valign="top"><a href="images/mfd-target.png"><img src="images/mfd-target.png" alt="The MFD Target page with a hostile Gladius"></a><br><b>Target</b> · the locked hull as the Garage pictures it, red while hostile, then stance, hull, motion and signature</td>
    <td valign="top"><a href="images/mfd-charge.png"><img src="images/mfd-charge.png" alt="The MFD Fracture charge page"></a><br><b>Fracture charge</b> · the mining laser's charge against the window, the crack, and rocks cracked</td>
    <td valign="top"><a href="images/mfd-callout.png"><img src="images/mfd-callout.png" alt="A callout card over the Mission page"></a><br><b>Callout</b> · what the voice just said, over the page for six seconds</td>
  </tr>
</table>

Taken from the app's own pages at 600 × 600 against a copy of a real install;
the plan, the location and the Garage picture are that install's. Target,
Fracture charge and the callout need live screen reading in a running game, so
those three were fed a staged lock, rock and voice line instead. The pages and
layout are the app's; the readings are made up for the picture. On Target the
readings start under the ship and carry on below it; DOWN scrolls to them.

## Plan

- [x] Keep MFD mode optional and separate from the regular overlay.
- [x] Give each MFD an independent window and selected page.
- [x] Use the default F16 MFD device numbers and clockwise OSB numbering.
- [x] Add a visual monitor layout with draggable, resizable MFD openings,
  exact pixel fields, shared-monitor and separate-monitor presets.
- [x] Add a full-size alignment preview, USB button tester and saved placement.
- [x] Start with focused Nav, Task and Status HUD pages, using the existing live
  stream and briefing API. Each frame now starts at Home and remembers its own view.
- [x] Extend the compact pages to flight-plan actions, cargo and contracts.
- [x] Make every button reassignable, with the rockers bindable rather than
  guessed at.
- [x] Black out the rest of a monitor carrying panels, so the desktop stops
  glowing around the edge of the frame.
- [x] Read what the briefing already carries: focus, claim, services, shopping,
  stash and mining were fetched every poll and discarded.
- [ ] Verify physical frame alignment and default USB inputs on the cockpit.
- [ ] Name the four rockers once hardware says which number each one reports,
  and decide whether any of them earns a default.

## HUD design

These are cockpit instruments, not the dashboard reduced to a smaller window.
An MFD page must answer a question useful during flight, with a short hierarchy
and controls aligned to the physical buttons. Page changes stay under the
pilot's control; a detected ship must not silently rearrange the buttons.

- **Nav:** where am I, where am I going, and which ship did the logs identify?
  A quantum destination takes priority over the next planned stop. The system
  map is a separate page in Flight.
- **Task:** what do I do next? Show the first outstanding stop and its next
  unfinished instruction, including the quantity and unit the pilot entered.
  Planned loads are never presented as detected cargo in the hold.
- **Act:** the same stop's outstanding work as a list, with a cursor, so one
  line can be ticked off from the frame. Up and down move the cursor here
  rather than scrolling. A stop with nothing left offers itself instead, since
  crossing the stop off is then the only thing to confirm there.
- **Cargo:** what did I mean to carry, and what did a counter actually record?
  Never a manifest — see below.
- **Contract:** which contract am I on, and how many objectives are left? This
  session only, because that is the only session the store cannot answer for.
- **Status:** can I trust the source, and what state am I in? Session, elapsed
  time, pilot, this session's deaths and incapacitations, where the logs suggest
  you would wake, and the latest screenshot reading with its capture time. No
  fabricated fuel or shields.
- **Feed:** what just happened? The live timeline, newest first - the question a
  pilot has after looking away.
- **Crew:** who has the party channel named? A floor and never a roster: anyone
  already grouped up who never dropped produces no toast at all, so being absent
  means nothing. The page says so every time.
- **Money:** what is my trading rate, and how far is a goal at it? Commodity
  sales less what buying them cost, and nothing else the logs record - a trading
  rate rather than everything earned, which the page states. When a saved kiosk
  screenshot has supplied a balance (the mobiGlas bar has never read), cash on
  hand leads this page; logged movements after that shot make it an estimate
  rather than a claim.
- **List:** what am I shopping for, and how much of it am I holding? "Held"
  means seen in a stash listing, which records presence and never a count.
- **Ship:** what am I flying, what is it for, and what does losing it cost?
  The focus and the claim tables, both of which the briefing was already
  carrying. Reference and never a claim in progress - Game.log records no
  insurance claim of any kind.
- **Here:** the moment after landing. What this place can do for you, what on
  your shopping list it stocks, and what you left here last time. A stash
  listing is a sighting and never a count, which the page says.
- **Ledger:** what the logs actually priced, confirmed only. A request the game
  never answered for is not money that moved.
- **Mine:** where the deposit tables rank a rock highest. Tables, not sightings,
  and it says when a suggestion is the best anywhere rather than the best near
  you.

### Breaking the Now page apart

The dashboard's Now page carries fifteen cards, and they do not map one to one.
A card is something you scan at rest with a mouse; an MFD page answers one
question you already have, in four lines, with a glove on a button. So five of
them thickened a page that already existed rather than earning one:

| Now card | Where it went |
| --- | --- |
| Location, Ship | Nav |
| Flight plan, What to do next | Task and Act |
| Trade from here | folded into **Cargo** - a lead about the counter you are standing at |
| Session, Handle, This session, Wake up at | folded into **Status** - two counters and a regen hint do not each earn a page |
| Live feed, Party, Trading rate, Job in hand + Checklist | **Feed, Crew, Money, List** |
| Fleet and the ship card, Spending and Ledger, Mining, the place itself | **Ship, Ledger, Mine, Here** |

**Six of the briefing's nine fields were being fetched every five seconds and
thrown away.** The panel pulled `focus`, `claim`, `services`, `shopping`,
`stash` and `mining` on every poll and read none of them - which is why Ship,
Here and Mine cost no new call at all. Only Ledger needed one, and it rides the
thirty-second timer with the rest.

The cockpit menu is a tree. Home has Live, Travel, Operations, Resources and
Pilot, one per top button, and each opens its pages. The tree is data rather
than a screen-specific navigation rule, so a later feature can add a page or a
submenu without changing button, breadcrumb or Back logic.
Top buttons resolve against the visible level. Empty slots remain blank; live
data never reorders the menu. Back walks the full parent path, Home goes to root.

The goal form, the card show/hide controls and anything needing typed input stay
on the dashboard. The panels are click-through - there is no pointer, and there
never will be. Up to 1.4.85 that was only meant: Windows still gave a click on
a frame to the frame (docs/plan-display.md, *The solid window's pin*).

Both frames start at Home and remember their last screen independently. Fleet
catalogues, market browsing, historical tables and settings stay on the
dashboard - what came across is the question a pilot asks in the seat, never the
report behind it.

### Screenshots on the frame

The MFD does not read images. The optional screen reader is a dashboard and
overlay feature: it reads a saved screenshot only after the pilot turns it on,
then keeps a dated reading in the local store. The live snapshot carries only
the small result that a cockpit page needs. Status can name the latest reading;
Money can use a balance that a kiosk printed; neither page sees image bytes,
OCR boxes or the screenshot folder.

That boundary matters. The display keeps working when screen reading is off,
when Windows has no OCR engine, and when no screenshot has ever supplied an
answer. A missing reading is a sentence or an omitted row, never a made-up
zero. The full reading, its source and any disagreement with the logbook remain
on the dashboard's Log tab. See [screen-insight.md](screen-insight.md).

### How deep the menu goes

Two levels: Home, a category, the screen. It had three, and the middle tier
split two screens apiece - Route held Navigation and System map, People held
Crew on its own - so it cost a press on the way to everything and sorted
nothing. Each category holds four screens at most and the top row has five
buttons, so the level it replaced was never needed to fit them.

### The tree since 1.3.62

| Home button | Menu | Pages |
| --- | --- | --- |
| 1 | Live | Ship systems › (Flight, Power, Shields), Stores › (Weapons, Loadout, MSL), Target, Quantum (1.4.65) |
| 2 | Travel | Navigation, System map, Nearest services, Ship, Local intel |
| 3 | Operations | Mission, Plan, Event progress |
| 4 | Resources | Cargo & trade, Ledger, Mining, Earnings |
| 5 | Pilot | Session, Activity, Crew, Log |

Nicolas asked for the menus before Live to be looked at again ("optimize menu
structure specially anything pre live", 2026-12-18). Seen side by side, four
pages repeated a neighbour or held one thing on its own, so they were folded
in:

- **Contract into Mission.** Both led with the same contract (on the bench,
  "Bulk Covalex Shipment Needs Recovering" on each). Mission now also lists the
  journal's steps when it has no progress of its own, the issuer, when it was
  taken and how many more are open.
- **Shopping into Checklist, now Plan.** Both are plans made on the dashboard,
  and both sat empty until one was. Plan lists the flight plan's work, then the
  shopping lists, and pictures the lists. The cursor walks the work only.
- **Fracture charge into Mining.** Mining shows the charge, picture and rows,
  while a rock is cracking or a ping was read in the last two minutes, and its
  ranked places otherwise. A cracking rock now turns the page to Mining.
  Mining asks for the screen feed but does not wear its badge: it has plenty
  to show without one.
- **Server into Session.** The shard, its region, the time on it and your
  note follow the session's own lines.

The four ids stay in `pageIds`, so a frame saved by number still lands, and
lead to the page they joined (`pageAlias`). A button saved to one is stored as
its successor rather than dropped as unknown (`commandAlias`), and so are
Mission's old CONTRACT and LIST bezel commands. Mission's own top row is now
MAP, DONE, EVENT and HOME.

Two more changes the same day:
- **Live leads Home.** It is the menu used in the seat; the other four are read
  between flights.
- **Flight became Travel** so that FLIGHT names one thing: Live's flight
  page. Its id is still `flight` for buttons saved to it, and its icon is the
  map, because a crosshair beside Live's would make two of a kind.

Live's lines quote each page's own reading where they all used to say "Game
telemetry coming in": `FLYING · 676 m/s`, `All systems on`, `SHIELDS 82%`,
`4/4 RDY · DECOY 48 · NOISE 5`. Each is built from the model the page draws,
so it cannot say what the page does not. MSL's says
`As fitted · not a live count`: its fit comes off the ship model, which only
the page loads.

**Live in groups (1.3.64).** Eight pages on one row was "a mess of button"
(Nicolas, 2026-12-18). Live now has two submenus and two pages: Ship systems
(Flight, Power, Shields), Stores (Weapons, Loadout, MSL), then Target and
Callouts. Those two stay one press from Live because a fight needs them, and
Follow turns to Target on its own. **Callouts left in 1.3.68** ("callout not
needed", Nicolas, 2026-12-19). Target, Mining and every ship and stores page
already show each line on their callout strip as it is said (up to three, for
6 s). What goes is the page's longer memory, the last eight; the pilot
judged the strip enough. A button, deck key or
frame left on it opens Target (`pageAlias`). The ship and stores pages are three
presses from Home, the only pages that are. Each page's top row is its own
submenu's. A submenu's line on Live quotes the page it opens on. On foot,
SHIP reads BODY as FLIGHT does, so the on-foot cue never lights the name of a
ship you are not in.

Every menu and page was checked at 560, 480 and 360 px after the change: none
scrolls except Activity and Crew, which are lists.

The builder still recurses, so a branch that genuinely earns a third level
can have one by nesting a node in `groups` - nothing else changes. The
shipped tree simply has no branch that earns it.

### The HUD format

Overview pages lead with a full-width answer and supporting readings. More
opens the remaining details; Back returns to the overview before the parent
menu. Lists keep all their rows and scroll with Up/Down. Cargo keeps its
qualifier in both views. Source and caveat rows use labelled icons and short
operational text instead of dashboard instructions. Menus use icon tiles;
compact openings omit tile summaries when height is limited.

The glyph is looked up from the label, which is safe only because the labels are
a closed vocabulary written in this file. Anything unmapped gets a neutral mark
rather than a blank, so a column of icons stays a column.

**The disclaimer rows are gone.** A qualifier a pilot never reads is not doing
its job, and on a frame read in a second none of them were. The claim moved into
the label that *is* read - **TRADING RATE** rather than RATE with a footnote,
"2 of 5 seen" rather than "held" with an explanation of what held means,
**CLAIM, PER THE TABLES** rather than a paragraph about insurance. Two survive
on the frame, because misreading either would have a pilot act on something
false: Cargo says *Never the hold*, and Crew says *Absence means nothing*.
Everything else is in this file and on the settings page, where there is room to
read it.

**Map is a page under Flight.** The picture and its readings share a scroll
area, so a small opening can scroll past the map to read the location and route.
Navigation keeps the destination prominent without competing with a map.

### One strip of chrome, and words a frame can carry

The display had a header and a footer. The footer carried which frame this was,
which Cougar drove it, and a BTN-nn readout of the last press - a label for a
thing the pilot had just done with their own thumb, on a button printed in front
of them. On a 480 px panel whose edges already take 28%, that strip cost a whole
reading. Identity moved to the header where the rest of the identity already
was, and the footer went. What the frame has to say about a press now goes to
the action strip, which is pinned and was there anyway.

The qualifiers that keep each page honest had grown into paragraphs. They make
the same claim in a phrase now: *Counter receipts and your plan. Never the
hold.* / *Held: seen in a stash listing, not counted.* / *Reference: what the
tables say a claim costs. Never a live one.* Nothing was dropped, only
shortened - a HUD can carry a qualifier and cannot carry an explanation, and the
explanations live in this file and on the settings page. The lists came down
with them: four ledger entries rather than ten, eight feed lines rather than
fourteen.

**Shortening a list is not the same as reaching the rest of it.** The ledger cap
was a truncation: it showed the newest few, said there were more, and offered
nothing that could get to them — a cockpit frame has no scrollbar and nothing to
drag one with. It is paged now, three entries at a time, **UP** and **DOWN**
moving a page and the title carrying the position: *Ledger · 4-6 of 95*. The
window widened to thirty days with it, because paging through three days of
entries is not worth a button. Paging clamps at both ends rather than wrapping:
running off the end of a ledger back to today looks exactly like nothing having
happened. Entry names go through the same underscore rule the dashboard's ledger
table uses — a raw class name is one unbreakable token, and on a panel it takes
a line to itself and pushes the entry below it off the bottom.

### Two bugs the page rules could not have caught

Both were reported off a real panel, and both were the input failing to ask a
rule that was already right.

**Dimming was not refusing.** `dormant` decides which buttons have nothing to do
on the page in front of the pilot, and the only thing consulting it was a CSS
class. Done looked dead on Nav and still marked a task off, drawing its
confirmation on a page nobody was looking at. One rule now answers both the face
and the input, so what is shown and what is done cannot disagree.

**An index is not an identity.** The plan is re-read every five seconds, so the
line the cursor was on when Done was armed could be a different job by the second
press - which confirmed whatever was there. The arming press now records what it
was pointing at, and a second press against anything else stands down and says
the plan moved. A press while a write is in flight is swallowed as well: a toggle
sent twice puts the line back exactly where it started.

Neither was reachable from a test of the page rules, because the rules were
correct. `Panel` runs `mfd.js` itself under the same DOM stub the dashboard's
harness uses, and that stub already carries a fetch recorder - which answers the
only question either bug was ever about: did that press write to my flight plan?

**Act writes, and says so.** Confirming marks a line in the pilot's own flight
plan and tells the game nothing, which the page states on every visit. A press
arms; a second press on the same button commits; any other button stands it
down. One button rather than two, and no timer: a confirmation that expires on
a clock is one that expires while the pilot is being shot at. The instruction
they are confirming stays on screen the whole time.

**Cargo cannot be a manifest.** Game.log never states what is in a hold, so the
page shows two things that are not that and labels both: what the plan still
says to load, and what the commodity counters recorded this session. Quantities
are added up only where the pilot wrote SCU on them, and anything else is
counted beside the total rather than folded into it — two units are two
numbers. A haul bought last session, transferred from another ship or blown out
of the back is invisible to all of it, and the page says so rather than
implying a full hold with a confident figure.

**Contract is session-scoped on purpose.** `/api/contracts` reads the store,
and the store gains a session when the log rotates — so the contract being
flown right now is the one thing that report cannot show. The page carries the
open ones from the live session and points at the dashboard for the rest. A
contract with no journal objectives says the journal was quiet rather than
showing "0 of 0", which would read as no work left.

## Use

Run the desktop build, then choose **MFD setup…** from the tray. Drag the left
and right MFD areas onto the monitor or monitors behind the frames. Resize
from the corner; the rectangles represent the visible screen openings. The
monitor dropdown and pixel fields also allow precise placement. Arrow keys
move a focused rectangle; Shift increases the step.

**Show alignment preview** displays the rectangles at their real positions, and
from then on the frames follow the editor: dragging moves them under your hand,
coalesced to one update a frame. **Saving does not stop the preview** - it
writes the file and the frames keep following. **Stop preview** or closing setup
restores the saved state. Tick **Enable MFD displays** and choose **Save layout**
to keep them. Settings live in `mfd.json` under the Quantum Wake data directory.
Each display remembers only which page it is showing, in the WebView profile -
that is the one thing that genuinely differs between two frames in one cockpit.
Brightness and text size are shared and saved with the layout.

**The captions can be moved without moving the opening.** The rectangle is
the opening; the frame's twenty buttons are wherever the bezel puts them, and
on a monitor smaller than the frame - the 1366 x 768 panel this was found on -
the first button sits nearer the edge than the page's own layout, which put the
captions 14% of the width in from the sides and 12% of the height in from the
top and bottom. Resizing did not help, because the captions moved with the
rectangle, and the only way to put the first caption under the first button
was to drag the rectangle out past the opening, which put the display under
the bezel. Four fields under Width and Height - from left, right, top and
bottom, in pixels - now set where each row of captions starts and ends. Blank
keeps the default, and the placeholder says what that comes to on this panel.
They are stored per panel as `inset` in `mfd.json`, clamped to 45% of the side
so two rows can never cross, and reach a running frame the moment they change.


Both halves of that were wrong once, and together they made the editor feel
dead. Updates only reached the frames when a drag ended, so aligning to a few
pixels meant dropping the rectangle, looking up, and starting again; and `save`
cleared the previewing flag on the page while the controller separately dropped
back to a non-preview apply, so after one save nothing else arrived at all and
every later change needed another save to be seen. The page keeps previewing
across a save, and the controller keeps applying as a preview while `_preview`
is set.

**Screen** carries brightness, text size and **Dim when idle**, shared by both
frames and saved with the layout. The first two used to be four buttons on the
face.

Brightness has four levels rather than a slider — 40, 60, 80 and 100 percent.
A control that moves in five-percent steps cannot be pressed to a known place:
you nudge it until it looks right, and next flight you nudge it again. Four
numbered levels are a setting a pilot can hold in their head, and more to the
point they are ones a button on the frame can land on exactly. **Screen
brightness · 1 to 4** cycles them and wraps, and the button shows the level it
is on rather than a bare lamp icon; **Screen brighter** and **Screen dimmer**
still move one level each and stop at the ends, for the rocker the frame has
printed BRT. A value between two levels — a 70% written by an earlier build —
snaps to the nearer, going to the brighter on an exact tie, because a setting no
control can return to is worse than one that moved once.

Dimming is off unless a time is picked. After that many minutes with no button
pressed the frames drop to a third of the configured brightness, and the next
press of anything brings them back before it does whatever it was bound to do.
It never blanks them: a panel bolted into a cockpit is glanced at far more often
than it is pressed, and one that has to be woken before it can be read is worse
than one that is merely dim. Burn-in is not the reason - these are LCDs — so
the setting exists for night flying rather than for the panel's health.

**Button assignments** below the tester draws the frame instead of listing it.
Twenty-eight dropdowns of thirty-six options each is a thousand entries to read
past, and none of them said which key on the desk they meant. The page now shows
the twenty face buttons in their clockwise positions around a stand-in screen,
with the rockers in a row beneath, each carrying its number and what it does
today. Press a physical button and its position lights and becomes the selected
one; click a position to select it by hand. One grouped list underneath says
what that button does, sorted into menu positions, direct screens, menus and
controls. Changes reach a running alignment preview immediately, so a rebinding
can be tried on the frame before it is saved; **Save layout** keeps them along
with the placement.

## The system map and the corner of the frame

Flight contains a dedicated System map screen. Navigation quotes the distance
from the same model; the map and its text scroll together on smaller openings.

It is real geometry. `/api/map` carries the community starmap's own body
coordinates - 16 bodies in Stanton, 12 in Pyro, 3 in Nyx - normalised to the
outermost body so the renderer never needs to know it is drawing 43 gigametres.
Bodies sharing an orbit collapse to one ring, or Yela, Daymar and Cellin would
draw Crusader's circle four times over on a 150-pixel plan. Only the body you
are at and the one you are headed for carry a name.

**The whole plan is drawn, not just the next hop**: a quantum destination goes
in front of the tracked stops, because that is where the ship is actually
pointed and the plan resumes from wherever it puts you. Two stops at one body is
two jobs and one arrival, so consecutive repeats collapse rather than becoming a
leg of no length, and a stop in another system is counted in the caption rather
than drawn somewhere it is not.

The Nav rows quote the distance off that same view rather than measuring again,
so the picture and the number cannot disagree about where you are going. It is
**a straight line between body centres** - not a flight path, and not a quantum
route, because the game plots those and never writes one down. The caption says
so before the pilot has a chance to trust it. Travel *time* is deliberately
absent for the same reason: it would need a speed the logs do not carry, and an
estimate dressed as a reading is the one thing this app does not do.

**Location and next stop sit above the plot, not below it.** They were under
it, and on a 220 px opening that put the one fact the screen exists to answer —
where am I — off the bottom edge, reachable only by scrolling a map. The plot is
sized to leave room for them rather than to fill the panel.

**It marks a body, never a point.** Game.log names the place you are at and the
body it sits on; where you are on that body is not something it ever says, and
a dot on a surface would be an invention. The caption under the plan says so.
With no body positions - the community dataset off, or a system nobody has
mapped - it names the system it cannot draw rather than falling back to an even
ring that would look like geometry.

The atlas is fetched once and kept: reference data that changes when the game
does, and re-pulling 294 places every five seconds to redraw a plan that has
not moved is not what a panel left running all evening should be doing.

**The maker's mark** of the ship the logs last saw sits in the top-left corner
of every page, from the same sixteen logos the Fleet page uses. `mfd-core.js`
keeps its own copy of that table, because the panel cannot load fourteen
thousand lines of dashboard to read sixteen names - and the copy is safe only
because a test loads both files and fails when they disagree. Matching by code
alone is the bug that once left every maker whose code is not its name without
a badge, so codes and names both resolve, longest match first.

**The app's own mark** sits in the bottom-left of the display. It needed no
recolouring: mark.svg was already drawn in the same cyan the instrument uses,
and it is a comet at 16 px by design, which is the size a footer can offer. The
maker's mark has the top corner and this has the bottom one, and neither is
ever louder than a reading.

**The button faces carry an icon over the caption, and nothing at all where a
button does nothing.** The number used to sit there, labelling a button the
pilot is looking directly at - it is printed on the frame under their thumb. A
blank position now reads as blank. The icons are stroked paths rather than a
font: standalone mode makes no outbound request, and the glyph sets Windows
ships with are a lottery at 14 px. They inherit `currentColor`, so a pressed
button inverts its icon along with its caption for nothing.

## The backdrop

A Cougar frame is a bezel with a square hole in it, screwed over part of a
monitor. Everything the frame does not cover still glows - wallpaper, the
taskbar, whatever window is behind it - and in a dark cockpit that light leaks
around the edge of the bezel and washes out the instrument inside. **Black out
the rest of those monitors** fills every monitor carrying a panel with black,
around the openings. It is on unless you turn it off, and the monitor layout in
setup draws itself the way the monitor will look, so the switch explains itself.

Off is for anyone who put a panel in the corner of a monitor they are still
using and would rather keep the desktop than the contrast.

The openings are cut out with a **window region** rather than left to z-order.
Two topmost windows have no guaranteed order between them, and if the backdrop
ever won that race the pilot would get a black square where the instrument
should be - a failure that looks exactly like a crash. A window with holes in it
is not in that race. They are holes to the mouse as well: the backdrop is
click-through, and an opening is not the backdrop at all.

**The monitor the setup window is on keeps its backdrop off while setup is
open**, and takes it back when setup is closed or dragged elsewhere. Somebody
placing a panel on the monitor they are working on would otherwise cover their
own setup window with the thing they had just switched on, and the way back out
would be underneath it.

Disconnected monitors retain their saved placement and their panels stay
hidden. They are not moved onto the primary monitor. Changes in monitor
resolution clamp the live placement within the available monitor. Windows
monitor device names identify saved displays; if Windows renames a display,
select its new entry in setup.

## Default profile

The official [Cougar default diagram](https://ts.thrustmaster.com/download/accessories/pc/mfd/Cougar-MFD-leaflet.jpg)
numbers the OSBs clockwise: top 1–5, right 6–10, bottom 11–15 from right to
left, and left 16–20 from bottom to top. The [user manual](https://ts.thrustmaster.com/download/accessories/pc/mfd/MFD_COUGAR_Pack_User%20Manual.pdf)
names the default devices F16 MFD 1 and F16 MFD 2. Quantum Wake assigns them
to the left and right displays respectively; setup can swap or change those
assignments without changing the firmware.

| Buttons | Quantum Wake action |
| --- | --- |
| 1–5 | Context menu options; captions follow Home, category or sibling screens |
| 15 | Back: details → overview → every parent menu → Home |
| 13 | Home: cockpit category tiles |
| 10 | More / Less: secondary readings where available |
| 14 / 12 | Up / Down: select on Checklist, scroll elsewhere, including a menu too tall for its frame (1.2.7) |
| 8 | Done: arm, then confirm the selected checklist task |
| 20–16 | Side options (1.2.80), top to bottom; captions follow the page, blank where a page has none |
| Other OSBs and rockers | Unassigned |

A profile saved before 1.2.80 takes the side options on 16–20, because it
could not have chosen anything for them. A button cleared in setup is saved
as cleared and stays clear.

The category layout is stable as data arrives:

| Category | Screens |
| --- | --- |
| Flight | Navigation, System map, Nearest services, Ship, Local intel |
| Operations | Flight plan, Checklist, Contract, Event progress, Shopping |
| Resources | Cargo & trade, Ledger, Mining, Fracture charge, Earnings |
| Pilot | Session, Server, Activity, Crew, Log |
| Live (was Combat) | Target, Callouts, Flight systems, Power |

Server (0.12.4) names the shard the matchmaker placed you on - by its id,
since the game writes no friendlier name to the log - with how long you have
been on it, how many times before, and the note you wrote on the dashboard's
Servers page. It is the page to read right after the loading screen: a note
that says "two 30ks last time" is a reason to relog now and a complaint an
hour later. Pilot is the one category that fills all five buttons.

**Event progress** follows the campaign selected with **Track on Now** on the
dashboard; without one it follows an event contract in the journal, then the
most recently played campaign. It shows the overall bar as a logbook floor,
the next tier, the fewest recorded runs to it, and the current contract's point
award. Category bars are available under **More**. Campaign selection, reward
browsing and route planning stay on the dashboard, where they have room.

**FLIGHT** and **POWER** (1.2.83) are pages where every edge button is one
switch of the ship, the F/A-18 way: the legend is boxed while the game says
the switch is on, dashed and blinking while the gear or VTOL is moving, and a
press flips it. They replaced Landing (1.2.77), Power, Shields (1.2.80) and
Ship systems (1.2.81), which were rows of sentences and buttons whose effect
no page could show; a button or a frame saved on one of those opens its
successor (`land` → FLIGHT, `shields` and `systems` → POWER).

| Page | Top row (1–5) | Side column (20–16) |
| --- | --- | --- |
| FLIGHT (`fly`) | GEAR, VTOL, LIGHTS, DCPL, POWER page | G-SAFE, ESP, LIMIT, PROX, NIGHT VIS |
| POWER | ENG, SHLD, WPN, FLT RDY, FLIGHT page | DECOY, NOISE, GIMBAL |

Every one is the game's own **toggle**, pressed through the app the way voice
commands are, and only while Star Citizen is the window in front. Toggles on
purpose: 4.10.3 takes no commands over telemetry, only keys, and the explicit
on and off actions have no key by default. The box shows which way a press
will go before it is made. Which state lights a legend is read on the server
by the same table as the Stream Deck's lamps (`ActionStates`), and sent as
`lit` with `/api/telemetry`, so the frame and the deck cannot disagree. The
flight assists are read from `enabled`, not `active`: a Hull B on a pad sent
proximity assist enabled with no active, and G-safe carries its own "disabled
by boost" flag, so active is the assist acting at that moment. That reading is
from field names and one session; it has not been seen flipping by hand.

The centre shows only what the game sends:

Both are drawn as instruments (1.2.84), SVG built element by element; the
first version's big figures in boxes read like a spreadsheet, and he found it
"not very visual".

- **FLIGHT**: FLYING or LANDED with GEAR UP (gear retracted below 100 m while
  descending) and PROXIMITY (the light lit) in amber beside it. Then a speed
  dial whose full scale is the first of 50, 100, 250, 500, 1000, 1500 or
  2500 m/s the speed sits under (below 92 %), so a hover and a NAV cruise
  both move the needle. A radar-altitude tape from the ground to 1 km,
  logarithmic so the last 30 m take half of it, with the 0–300 m landing band
  shaded and the ship drawn side-on at its height, legs out when the gear is
  (blinking while it moves). In space the radar altitude is the stream's "no
  reading" value (`float.MaxValue`, or on 5.0 any figure past 250 km: see "No
  ground on 5.0"), and the tape says NO GROUND. A climb and
  sink bar to ±50 m/s, amber when sinking faster than 5 m/s below 300 m. A G
  dial to 10 G with the stream's peak (`g_meter.max`) marked in red.
- **POWER**: the ship from above inside its shield bubble (lit when
  `shield_generators` is on, dashed when off), engines glowing when on, and a
  light per gun the frame lists (green ready to fire, amber powered, dark
  off), with WPN ready/total under it. Rings down the left for hydrogen,
  quantum fuel and boost, each only when the frame carries it (4.10.3 never
  sends quantum fuel); rings down the right for decoys and noise left, amber
  at three or fewer. Underneath, the ten warning lights as a caution panel,
  in the game's order (PWR WPN THR SHLD COOL / QDRV RADR PROX HIT MISL): dark
  when the stream leaves it out, green NOMINAL, amber MINOR, red MAJOR. A
  line names any power plant, coolers, life support or sensors that are off,
  since they have no button. The DECOY and NOISE legends carry the count as
  well.

Rendered against the mock (a Hornet, not a recorded ship): an approach at
74 m sinking 47.8 m/s with the gear deploying, and a missile-and-hits moment
with SHLD amber and HIT red. Not yet seen on the Cougars in game.

The pip split and the shield faces' levels are not on either page because the
game does not send them (docs/telemetry.md); the 1.2.80 pip and face buttons
went with the pages that had them. Since 1.3.53 POWER shows the pips read off
the game's own power screen instead, the one figure on these pages that is
not sent; see [Pips off the game's power screen](#pips-off-the-games-power-screen-1353). They are still commands in setup for any
button. Without telemetry, or out of a ship, the centre is one line saying
why, and the buttons still press.

### Menus and the other drawn pages (1.2.97–1.2.98)

Nicolas, 2026-12-01: "the home is 5 big icon and dont fit the mfd cougar",
and "we need to have more of visual like that". Home and the five menus under
it were cards two to a row, so the fifth was off the bottom of a 631 × 601
opening. A menu is now five legends, icon and name, in five columns under the
top buttons that open them, numbered with the button, and a board of one line
per option underneath. Rendered from a copy of his data: Home fits at
631 × 601 and 480 × 480 with room left. Only Live carries a lamp, because it
is the only menu whose every page needs a feed (telemetry for FLIGHT and
POWER, screen reading for Target and Callouts). A lamp lit by any text at all
was tried first and lit beside "No ship identified", so it went.

Target, Nav, Cargo and Fracture charge lead with a picture, and their first
row stays under it as the headline; the rest is behind More details. Each
draws only what that page's rows already read:

- **Target**: the hull picture, smaller, over a range dial to 10 km on a log
  scale, red when the lock is hostile. Closing or opening is the one figure
  worked out rather than read, from two panel readings at least 2.5 s apart,
  and anything under 5 m/s is called holding, because two reads of one range
  can differ in the last digit. Then stance as a lamp, how the hull looks on
  a sound / damaged / critical bar, speed (none once stopped), EM, IR and CS.
- **Nav**: the plan's bodies on a strip spaced by the System map's
  straight-line gigametres (body centre to body centre, never the route
  flown, and it says so), a dashed, moving line while in quantum, and a
  three-bar lamp for the location's confidence. With no legs it draws where
  you are and the next stop, and says it has no distance.
- **Cargo**: the load planned at each stop still to come as a column, and a
  stop whose load has no SCU figure as a dashed box with a question mark,
  not a zero. Bought against sold at counters this session beside it. The
  "not a hold" qualifier row stays under it in every view, as before.
- **Fracture charge**: crack % as a ring, and UNDER / WINDOW / OVER with the
  one the reader says lit. The three zones are drawn even, because the
  reader knows which side of the window the charge is and how many bars
  under, not where the window sits on the game's bar. A pip per rock cracked.

Rendered at 631 × 601 against his copied data with a stubbed live reading
(a hostile, damaged lock at 1.84 km; a charge 1.5 bars under). All four fit
without a scroll; Target needed its picture and dial shrunk twice to get its
headline in. Not yet seen on the Cougars in game.

Then (1.2.99, "continue to improve all overall") six more, the same rule:
the picture only shows what the rows read.

- **Mission**: objectives as a ring when the journal counts them, else the
  plan's stops done of all; the stops along a line, done dim, next lit and
  named; reward and time on it when known.
- **Contract**: a segment per objective step, lit as done; taken how long
  ago; a pip per other open contract.
- **Event**: each bar of the campaign with a tick per tier (sorted, so a
  game file listing them out of order still ticks in order), filled to the
  logbook's floor and captioned as a floor.
- **Money**: cash on hand, marked an estimate when carried forward; the
  rate; fourteen days of the 30-day ledger the page already fetches, in up
  and out down. Not a goal bar: the goal's hours are target ÷ rate and do not
  count cash, so a bar of cash against the target would have disagreed with
  the figure beside it.
- **Mining** and **Shopping**: a bar per place (aUEC a rock, here lit) and a
  bar per list (a segment per item when 24 or fewer). The picture is the
  whole list, so these keep no headline under it.

The layout rule became one class, `pictured`, set from what was drawn rather
than from the page's name: a page with nothing to draw (no lock, no open
contract) keeps its rows first and says why. Rendered on his copied data
(Mission, Event, Money, Shopping) and fixtures (Contract, Mining, since he has
no open contract and the copy has no mining ranking); Target and FLIGHT
re-rendered unchanged.

1.2.100 added the last two worth a picture:

- **Ship**: the live state names the ship and not its class, so the class
  comes from the Garage's own list of ships flown (`/api/fleet/hangar`,
  matched loosely, since the log writes `MISC_Hull_B` and telemetry
  `MISC Hull B`), asked for only while Ship is up. The picture follows
  Target's order: the Garage's paint, the stock render, the silhouette, a
  mark. His Hull B has a render and no silhouette in the game files (the
  icon route answers 404), so it shows the stock paint. Size, sorties and
  hours come from the same list (71 × 16.7 × 10.7 m, 51 sorties, 3.8 h on his
  copy). The claim bars draw only when the tables have a figure; the Hull B
  has none.
- **Session**: a twelve-hour face with the arc from the logged start to now
  (full past twelve hours), deaths and incapacitations as pips, and the
  likely wake-up place.

The rest stay as words on purpose: Checklist, Activity, Crew, Log, Server,
Here, Services and Callouts are lists of sentences, and a picture of a list
of sentences is the list again with less room for the words.

The frame that follows the action (with *Landing* ticked since 1.2.123; see
*Fewer page changes* below) turns to FLIGHT by itself below 300 m when
descending (vertical speed under −0.5 m/s) or with the gear out, and not on a
pad, a level pass with the gear up, or a take-off: from 1.2.107 a ship
climbing faster than 0.5 m/s is not landing, gear or no gear, because the
frame turning to FLIGHT on every lift-off was not wanted. It goes back 20 s
after that stops being true, like Charge. A lock or a rock still comes first.

Only one frame does this: the right one unless setup's *Follow the action*
says left or off. The other frame changes page only when pressed. From 1.2.107
to 1.3.67 a lit MISL or HIT light in the game's telemetry, or a "Missile
inbound" callout, turned it to Target too. Since the stream says nothing about
what is locked, Target then read NOTHING LOCKED through the fight. **Since
1.3.68 only a lock opens Target** ("we should only go to that page if we
target something", Nicolas, 2026-12-19). The warnings are still said and
still on the strip of whatever page is up. Without screen reading, Follow
therefore never opens Target.

**A lock is two reads** (1.4.24). "The target flickering when we don't target
anything still happens quite a bit" (Nicolas, 2026-12-19). That evening the
right frame went to Target 38 times and came back. Eleven of those stays
lasted 10.49 to 10.51 s, the shortest the rule allows: one panel read, the
lock's six-second grace, then Target's own six seconds before going back. The
screen is read once a second, so a lock seen only once is a single frame, and
the combat log already refused to keep one ("as often a misread figure as a
ship"). Now nothing shows a target until two reads at most 2.5 s apart agree
(`CombatWatch.ConfirmWithin`): Follow, the Target card, the cockpit display
and FLIGHT's fight view all read the same picture, so all of them wait the
extra second, and a switch to another ship leaves the card empty for that
second too. What the reader saw in those frames is not recorded anywhere,
so the eleven are the floor of what this removes. The other 27 stayed
longer, 10.9 s to 177 s; eight of them under 12.1 s are probably two or three
reads, and whether those were misreads too needs a screenshot of one.

**BODY (1.2.122)** is the pilot on the glass, the overlay's You card for the
MFD. Since 1.2.124 it is not a page of its own but what FLIGHT shows out of
the seat - "when not flying the flying should become body" (Nicolas,
2026-12-04): the FLIGHT legend reads BODY with a figure for its icon, the
title says Body, the ship's switches around the page go blank and press
nothing (gear and VTOL mean nothing on foot), and the picture fades across
(380 ms) each way, so the pilot sees the page change face rather than
wondering whether a button was pressed. A frame left on the old BODY page
opens FLIGHT. On the dashboard the Now panel becomes
the pilot the same way, and *All readings* lists the body in the seat too. It was first asked for
as "if we are in telemetry on the Live, we should also switch to on foot
stats". Health, oxygen, food and water are rings,
coloured with the overlay strip's watch levels from `ReadingLevels.cs` (health 75%,
oxygen 50%, food and water 30%; amber under, red under half), so a ring turns
when the strip starts naming it; heart rate (the heart beats at that rate),
body temperature, gravity, outside temperature and the air are boxes, and a
red ring or no air goes up in the status line as `WATER LOW` or `NO AIR`. It
was Live's sixth page in 1.2.122-1.2.123, and the frame that follows the
action goes to it (FLIGHT, now) by itself when the game's locomotion says `ON_FOOT` or `EVA` - never guessed
from a missing ship (since 1.2.123 only with *On foot* ticked; see below). Sitting down sends it straight back to the page it came
from, with no 20 s wait. Unlike a fight, a walk can last an hour, so a pilot
who presses off BODY keeps the page they chose until they next sit down and
stand up again; turning back five seconds after every press would take the
frame away for the whole walk. Target and landing still come first.

**Fewer page changes (1.2.123).** "We keep changing the HUD screen, so I'm
pondering if we should switch as much as we do" (Nicolas, 2026-12-04). Every
rule above was right alone; together, a landing and a walk to the hold was
four page changes in about a minute without a press, and a frame that moves
on its own is a frame the pilot cannot trust at a glance. Real cockpits
rarely page a display under the pilot; they light the option and let the
pilot press. So, in `QwMfd.followStep`:

- Each reason is a tick in MFD setup (`followSwitch` in `mfd.json`: `fight`,
  `landing`, `mining`, `foot`). Missing means the default, the fight alone;
  an empty list is a pilot who unticked everything, and is kept.
- An unticked reason is a **cue**: the button for its page is boxed and
  glows for 8 s, then stays boxed while the reason lasts. When the page is
  not on the frame, the nearest menu on the way to it is lit instead
  (`QwMfd.cueCommand`), down to HOME - always one press closer.
- A ticked reason has to **last** before it moves the page: Charge 1 s,
  FLIGHT 3 s, BODY 5 s, Target at once. Meanwhile a page the frame chose
  earlier stays up rather than going back and coming out again.
- After the frame gives the pilot's page back, only a fight takes it again
  for 15 s. From one chosen page to the next is not held up.
- **Pressing away** from a page the frame chose, while its reason lasts,
  is a no to that reason until it has been over for longer than its own
  grace (6 s for a fight, 20 s for landing and mining, at once for on
  foot). In 1.2.122 only BODY worked this way; a fight used to pull the
  pilot back five seconds after every press.

No count of switches per evening was taken before or after; the change is
judgement, not a measurement.

**Keys.** On this install (checked 2026-11-29 against the live profile) gear
is N, VTOL K, lights L, decouple C, night vision RAlt+L, engines I, shields O,
weapons P, flight ready RAlt+R, decoy H, noise J, gimbals G, doors RAlt+F1,
door locks RAlt+F8 (DOORS on POWER's last left button, DOORS and LOCKS on
WEAPONS, since 1.3.20). G-safe, ESP, the
speed limiter and proximity assist have none. A button without a key is
dimmed with a dashed frame, and a press says so and points at setup. Setup's
**Ship functions with no key** lists each with a free chord, found in the
same pass as the Cougar section's so the two never offer the same one (here
RCtrl+F5–F8, after the Cougars' RCtrl+Numpad 1–0 and RCtrl+F1–F4), and binds
them on a confirmed click through `/api/controls/bindings`. The 1.2.80
"press again to bind" asked that question mid-flight under the thumb, and is
gone.

**A button the game reads for itself is never pressed by a page.** The game
sees the Cougars as joysticks "F16 MFD 1" and "F16 MFD 2", and a binding
there makes the same press do two things. `/api/mfd/game-buttons` lists them
from the live keybinding profile, by device name, not instance number. On
those buttons the legend keeps its name in amber with a dashed amber frame,
and a press is refused with the game's action named; the page says once how
many there are and that MFD setup can move them. On this install that is most
of the left column on both Cougars (MFD 1: 1, 4, 7, 9, 10, 13, 15–20; MFD 2:
1, 5, 7, 11, 14, 19–22, 24): rendered against the mock with this install's
profile, seven of FLIGHT's nine switches were the game's. Showing IN GAME on
each, as 1.2.80 did, filled a page with one word and said nothing about it.

The menu that holds them was called **Combat** until 1.2.77 and is now **Live**
(LIVE on the button). Its id is still `combat`, so a button saved to that menu
opens it as before. Flight already had a page on each of its five buttons.

**Freeing the Cougars** (1.2.81). Setup has a "Buttons Star Citizen also uses"
section that lists every game binding on the two Cougars, and what each one
becomes: the keyboard key the action already has, or a free chord (found the
way voice finds spare keys, all of them different). Nothing is written
until the pilot presses "Move them to the keyboard" and then confirms. It goes
through `/api/controls/bindings`, which backs the profile up and writes it
while the game is closed, or hands over an import file for `pp_rebindkeys`
while it runs. Each Cougar binding is removed by its exact input
(`js6_button16`); the action's other bindings are left alone.

Previewed on this install's profile, 2026-11-29 (not applied): 23 game actions
on 22 buttons. Nine keep a key they already have (docking camera 0, hail 9,
eject RAlt+Y, master mode B, mining modules LAlt+1/2/3, night vision RAlt+L,
self destruct Backspace). Fourteen get new chords: RCtrl+Numpad 1–0 and
RCtrl+F1–F4. None would be left without a key. A test applies the same kind of
change list and checks the buttons come out free and the new keys stand. The
moved actions (doors, locks, docking camera, hail, master mode, jump, expand
and retract, eject, self destruct, the mining modules) are commands in setup
for any button.

### The Live pages, the standard way (1.2.106)

Nicolas, 2026-12-02: the top buttons should be the menu on the Live pages,
and the left and right columns the actions. Until then FLIGHT and POWER put
four switches on the top row and crossed to each other on the fifth, so the
Live menu was a Back away. Now the top row on every Live page is Target,
Callouts, Flight, Power and Shields, the way any menu's pages switch between
siblings, and the switches go down both sides: `pageSides` on 20 to 16, and
`pageRights` on 6 to 10 through the new `right-1` to `right-5` slots. Where a
page has no switch on the third or fifth right slot, those are Done and More,
which is what 8 and 10 were. A profile saved before the column existed has
nothing on 6, 7 or 9 and Done and More on 8 and 10, and gets the column; one
that ever had it keeps what the pilot chose.

**SHIELDS** is a page again. The 1.2.80 face buttons were rejected because
they changed something no page could show, and that is still true: 4.10.3
sends whether the shields have power and nothing about the faces. Nicolas
asked for the page anyway, so it draws what was pressed rather than a reading:
the ship from above with front, rear, left and right, and from the side with
top and bottom, each face heavier for each raise (three steps at most) and the
last one lit, under the words AS PRESSED. Balance clears it, and so does
another ship. Each face is on the side of the frame it raises - front, left
and rear down the left, top, right and bottom down the right, with Balance
under them - and the rear face is called REAR, as its button always was,
because BACK is the frame's way out. On this install all seven had keys
already (RCtrl + F2 to F8).

**High altitude.** The radar tape runs from the ground to 1 km on a log
scale, which is right for a landing and said ">1k" at 18 km. Above 1 km it is
now a linear tape in kilometres, its scale picked the way the speed dial's is
(5, 10, 25, 50, 100, 250 km; 18.25 km reads on 25), with the height filled
as a column and written beside the ship. When the radar has no reading and
`altitude` (above sea level) has one, that is drawn instead, captioned ALT
rather than R-ALT. The first real 5.0 evening sent it in 9,610 of 31,799
in-ship frames, 1.1 to 32 km. Checked on the test bench with the radar held at
18,250 m and at 240 m.

**No ground on 5.0** (1.4.20). On the first real 5.0 evening the radar
altitude came in every in-ship frame, and away from a surface it was either
float.MaxValue (12,943 frames) or about 5.946×10¹⁰ m (4,779 frames), never
only the first. The page printed the second as "R-ALT 59462263.0 km" across
the ship. A radar altitude is now a height only under 250 km
(`QwMfd.RADAR_CEILING`): its real readings reached 22.6 km, with one frame of
127 km, and nothing came between that and 59 million km. Past it there is no
height, so the packed page gives the room to the quantum drive, no approach
is drawn, and GEAR UP cannot fire; a sea-level height sent beside it is shown
as ALT. Every height is written in at most five characters with a unit that
fits (`QwMfd.heightParts`: m, km, Mm, Gm), and the packed page's side columns
clip whatever does not fit rather than letting it run across the ship.

**Who runs the Cougar buttons** (1.2.104). The section became a switch,
Quantum Wake | Star Citizen, because freeing the buttons was one way only:
the profile no longer said what had been on them. Handing them to Quantum
Wake keeps what it took (`controls\cougars-handed-over.json`, per channel)
by Cougar and button, not by `js` number. Giving them back resolves each
Cougar's joystick number in the profile as it is then, so a Cougar plugged in
the other way round since still gets its own buttons, and one the profile has
no line for is listed as waiting rather than put on another stick. The bindings go
back alongside whatever else uses the button: MFD 1 button 15 carried both
Open/Close Doors and Close All Doors here, and the ordinary binding change
moves an input off every other action. The keys the actions were given stay.
Which half is lit is read from the live profile, never from the last click.
Checked on the test bench against a copy of this install's profile: 23
actions on 22 buttons handed over and given back, the second as an import
file because the game was running.

That import file is why the switch looked broken (1.2.109). On 2026-12-03,
with the game open, a Confirm for Quantum Wake at 13:15 wrote
`layout_quantumwake-cougars_exported.xml`, the profile stayed as written at
13:12 with 23 game actions on the Cougars, and the switch, read from it, lit
Star Citizen again; only a status line said what had happened.
`/api/mfd/free-cougars` now answers `gameRunning` and `pending`. `pending` is
the newer of the two Cougar import files when it was written after the profile
and goes the other way from it, with the console command. The page outlines
that half as waiting, says what to type, and its Confirm says beforehand that
it will only save an import file while the game runs. Loading the file has the
game rewrite the profile, which ends the wait.

It did not end it, and that showed the import had never worked for the
Cougars (1.2.110). The game logs every import it loads (`%SAVEDATA%/Controls/
Mappings/<file> loaded. Enjoy!`) and saves `actionmaps.xml` in the same second:
it did so at 13:12:02 for `layout_quantumwake-bindings_exported.xml`. Against
the copy the app kept at 13:11:23, 9 of the 10 bindings that were in the
profile and not in that file were still there after the load, so an import
is laid over the profile, not put in its place. The Cougar import only left
the bindings out, so even loaded it would have changed nothing. A removed
stick binding is now written as the game writes a cleared one, `js6_ ` (57 of
those in the same profile, 66 in the import the game loaded), in the live
profile and the import alike. Giving back takes the cleared line off before
the binding goes back. On a copy of this profile all 23 removals were carried
as cleared lines and all 23 came back. Whether the game honours a cleared line
from an import has not yet been seen in a load.

The same change stopped one move from pressing the guns. Jump Drive -
Request Jump has no keyboard key, and its default mouse binding is the left
button, so the plan kept it "on" left mouse. It now counts as needing a key
of its own, and gets RAlt + F3 here.

**Target** says something only with live reading on (Callouts did too until it was retired in 1.3.68): the
target panel is read off the screen, and the logs know nothing of a lock. **Target** (1.2.3, 1.2.6)
draws the locked ship the way the dashboard's Garage pictures it, tried in the
Garage's order: the paint picked for that hull in the Garage, else the game's
own render of its first paint, else its silhouette, else a plain ship mark. A
Garage set to tinted silhouettes, or a hull set to its silhouette, puts the
silhouette first here too. It used to show the hologram cut from the screen,
reloaded on every read even when nothing had changed; the hologram is now read
only for the hull's damage, still shown as sound, damaged or critical under the
picture, and the picture changes only when the lock does. The silhouette step
matters more than it looks: 66 of the 318 classes in the signature book have no
game icon. A hostile lock is ringed or tinted red.

DONE and MORE disappear where they have no action; Up/Down dim when there is
nothing to move. Home and Back retain their positions across menus. Direct page
shortcuts, category shortcuts, text size and brightness commands remain bindable.
Custom profiles are preserved; Restore defaults and Save layout adopt this menu
profile. Keep Home or Back bound for hardware navigation out of a submenu.

Every one of those is a default rather than a rule. **Button assignments** in
setup rebinds any of the 28 buttons to any page or action, shared by both
frames — they are the same physical device, and the one thing that differs
between them, the page each is showing, the displays already remember for
themselves. **Restore defaults** puts the shipped profile back.

A saved map is the whole answer, not a patch over the defaults: a button the
pilot clears stays cleared, and clearing every one of them leaves a blank frame
with every position on the setup diagram reading as unassigned. Falling back per button would mean an
unassignment quietly undoing itself on the next reload, which is the one thing
that would make a custom profile untrustworthy.

**The four rockers ship unassigned, deliberately.** They report as buttons
21–28, and nothing in the leaflet or the manual says which rocker is which
number — so a default here would be a guess printed as a fact. Press one, watch
the setup tester name the number that answered, and bind it. The row lights up
as it is pressed, which is the whole discovery procedure.

Screen brightness — and idle dimming with it — changes the rendered page, not
the Cougar LEDs. Native
USB reads use Windows Raw Input (`RIDEV_INPUTSINK`, so presses arrive while the
game has focus) and do not consume game inputs or send keystrokes. A button
also bound in Star Citizen can therefore affect both. No T.A.R.G.E.T. profile
is needed. A device is recognised by its HID product string, `F16 MFD 1`–`8`;
a virtual controller replacing the default devices and renamed devices are not
supported. Setup reports missing devices; duplicate MFD numbers pause input for
those numbers. Held buttons do not repeat. Raw Input reports only changes, so a
button already held when an MFD connects counts as a press at that MFD's next
report.

The browser links on the Overlay page preview the layout and data without
native USB input. Opened that way the editor has nothing to detect, so it draws
one invented monitor - and says so on the rectangle itself, not only in the
banner above it. That is worth the words: an example drawn like a detected
monitor reads as "Quantum Wake can only see one of my three", and did exactly
that on a three-monitor machine. It cannot save desktop settings outside the
desktop host either.

### WEAPONS (1.3.14)

Nicolas asked on 2026-12-03 for whatever more the telemetry could give, and
only that. With the game up (LIVE 4.10.201, seated in a Clipper) the stream's
definition matched the app's table with 0 differences, and a minute of frames
carried nothing the table did not know. Its unused part was the guns: each one
named (`GATS_BallisticGatling_S3_967422019700`, the class with the ship's
instance number on the end), with `is_powered`, `ready_to_fire` and
`contained_in_preset`. POWER only counted them.

WEAPONS lists them one to a line: a light (green ready, amber powered and not
ready, dark off), the size, the game's name, the state in words, and a diamond
when the current weapon group fires it. Above them are weapons power, the ready
count and the group's name, the last only when `preset_name` is sent: it was
not in that minute of frames, so it is unverified. Under them are gimbals,
staggered fire and the decoy and noise counts. proto3 leaves a false out, so a
gun whose flag is missing has that flag off. Nothing else is drawn: the stream
sends no heat, ammunition or damage for a gun.

The names come from `GET /api/mfd/weapons?cls=`, which takes the instance
number off (six digits at least, so a class ending `_01` keeps it) and reads
the game's item catalogue: Mantis GT-220 Gatling and Omnisky IX Cannon for
the Clipper. The page asks once per loadout, and again every 30 s while a gun
is unnamed, because a server that has just started answers nothing until the
catalogue is read (about 45 s on the bench). Until a name arrives, a gun shows
its class read as words (LASER CANNON).

Buttons: weapons power, next and previous weapon group, and staggered fire
down the right, and decoy, noise and gimbals down the left, as on POWER.
Staggered fire is lit from `weapons.settings.staggered_fire`. The group
buttons have no lamp: the stream says which guns are in the group, not which
group it is. The Live menu holds six pages now, so WEAPONS is on its side
column and on POWER's fourth left button. The top row stays the first five.
Checked on the test bench with a Hornet's four M4As held in every state.

### Guns by name, flight modes, radiation, down, and a record (1.2.141)

Telemetry the stream already sent, put on the pages. Everything here stays
within the rule that a live page shows only what the game reports.

- **POWER's gun row** (1.2 only: on 1.3 the WEAPONS page above already
  lists every gun, so 1.3.43 keeps the code and does not draw it). The ship
  picture lit a dot per gun and said "1/2 ready". Now a row under the lamps lists each gun with a lamp (green ready,
  amber powered but not ready, dark off), its size, the game's name for it
  and the word, and the firing preset over them.
  - Names come from the server: the stream names a gun by entity
    (`AMRS_LaserCannon_S3_961684292478` on the 2026-11-29 Hull B), and
    `TelemetryGuns` takes the number off and asks the install's catalogue
    (`LogLibrary.ItemName`), once per class. A class nothing names is shown
    as the class.
  - A gun the frame says is not `contained_in_preset` is dimmed and says
    NOT IN PRESET.
  - The preset is `preset_index` as the game numbers it. Whether 0 is the
    first group is unchecked: the Hull B had one preset, and so sent no index.
    `preset_name` is never sent.
- **FLIGHT's modes.** DECOUPLED and CRUISE sit boxed beside FLYING: flight
  modes the page has no button for. DECOUPLED uses the deck's DCPL reading
  (`ifcs_coupled.active`), but only where the ship sends `enabled`, so a
  frame with no flight settings says nothing. CRUISE reads
  `ifcs_cruise_mode.active` and has never been recorded on.
- **BODY's radiation.** A RADIATION box beside AIR, red and named in the
  warnings above zero. proto3 leaves a zero out, so with the environment in
  the frame, a missing rate is NONE. No rate above zero has been recorded,
  so the figure is shown as sent, with no unit.
- **Down.** The stream has an `ACTOR_DOWNED` event. An event is one frame,
  and the page polls, so `TelemetryDowned` holds it on the server: down until
  a spawn, a respawn, a death or taking a seat, or five minutes. A death in
  the same frame wins, which is how the one real downed came. It is
  `downedAt` in `/api/telemetry`.
  - FLIGHT shows BODY with DOWNED at the top.
  - The frame turns to it at once under the fight's tick (reason `downed`).
  - No events section has been seen in any recording, so this is the field
    taken at its word.
- **Follow the action keeps a record.** Each frame posts what Follow the
  action did to `/api/mfd/follow-log`: a switch, a page given back, a cue
  lit, or a press away from a page it chose (`QwMfd.followEvents`).
  `MfdFollowLog` keeps the lines in `mfd-follow.jsonl` in the data folder,
  dropping the older half past 1 MB. MFD setup shows the week under the
  ticks, or the month when the week is empty: turns by reason, and how many
  were pressed away from within ten seconds. A turn pressed away from that
  fast is the frame being wrong, and 1.2.123's timings were never measured
  against anything.
- **A switch to Target keeps what was read (1.4.34).** The line gains a
  `read` field from `targetRead` in `web/mfd.js`: the name as read, stance,
  faction, range, speed and the likeliest hull, cut at 160 characters. By the
  end of 2026-12-19's evening the right frame had gone to Target 51 times
  (38 when 1.4.24 was written, before 04:35 UTC), and the record could say
  when and for how long but not what the reader had seen. The stays that one
  misread frame does not explain (27 of the first 38, above) wait on this
  field from the next evening's flying; nothing about them is known yet.

[mfd-in-game-checklist.md](mfd-in-game-checklist.md) lists what to look for
in a real game, these included, and `tools\record-evening.ps1` keeps the
stream while you fly.

### 5.0's own readings (1.3.44)

Star Citizen 5.0's telemetry sends what the 4.10 pages had to work around
(docs/telemetry.md, "What 5.0 adds"). The pages draw it as sent. Nothing
here has been seen in a real 5.0 frame.

- **FLIGHT**: NAV, SCM or STEALTH boxed beside FLYING, before DECOUPLED and
  CRUISE. CS n in amber with the warnings when the CrimeStat is above zero.
  While a quantum jump is aligning, travelling or cooling down, a QT line
  under the instruments gives the state, spool and calibration, destination,
  distance and ETA.
- **POWER**: HULL over the lamps, amber under half and red under a quarter.
  A figure above 1 is shown as sent, uncoloured. "Hull critical" is now a
  callout, under a quarter and again after 40 %. It is its own row in
  Settings → Callouts and is said in the Windows voice until a clip is
  recorded. It replaces the plan to read the Self Status screen
  (hull-critical callout, 2026-11-10), which had waited on screenshots.
- **SHIELDS**: a READ line under the picture, with the level and each face
  numbered in the stream's order. The picture stays "as pressed", and the
  caption still says so. The faces are unnamed in the schema, and putting a
  number on the wrong side of the ship would be worse than numbering them.
- **BODY**: CS n with the warnings.

### SHIELDS reads its faces (1.4.15)

The 1.3.44 note above held the faces back from the picture because "the faces
are unnamed in the schema". They are named now. The official protos (SDK
5.0.4, `types.proto`, `VehicleShields.faces`) say: "Per-face health ratio …
in face order: Front, Back, Left, Right. Count depends on the ship's shield
layout: 1 (bubble), 2 (front/back) or 4 (quadrant)". So where the stream
sends a count the protos describe, the page draws the reading, the same
picture as the Now page's ship panel, at this frame's size:

- **an arc per face** (front, right, rear and left on a quadrant ship; front
  and rear on a two-face one; one ring for a bubble), each as long as its
  share, amber under half and red under a quarter, with the figure beside
  the face's name;
- **the whole shield's level**, large, top right;
- **the hull's own outline** from the game files (`/api/fleet/icons/<class>`,
  the picture Fleet and Now use), turned nose up. The drawn fighter stands in
  where the install has none or the vehicle is a ground one, whose icon is a
  side view;
- **a press is a "+n"** on the face's name, the last one lit. With a reading
  beside it, the heavier arc of 1.2.106 would be mistaken for the level;
- **top and bottom stay as pressed**, in the small side view, captioned
  "TOP · BOTTOM AS PRESSED": the game sends neither;
- the READ line under the picture keeps the level and drops the faces, which
  the picture now names. A count the protos do not describe (three, six)
  stays numbered on that line and the picture stays the pressed one.

With no level sent (4.10, or a ship the stream does not describe) the page is
the 1.2.106 picture, with the real hull where there is one.

Checked on a test copy against the stand-in game, with its values held from
its control port and the frame opened at 760 px:
- front 62, rear 100, left 100, right 38 drew four arcs with the right one
  amber and "75%" beside them;
- front 18 turned red;
- with the values cleared, the pressed page came back.

Tests: `Mfd50Tests` (named order by count; the drawing; the fallback).
**Seen against the real game** (2026-12-20): four faces in every one of
31,799 in-ship frames, on a Constellation Mk V. **Still unseen:** whether the
order on a real ship matches the protos' words, and a two-face or bubble
shield. A hit on a known side would settle the order.

### FLIGHT, the page left up (1.4.16)

Nicolas, after the 1.4.15 SHIELDS page: "when flying you will rarely change
page ... have a flight [page] packed as much as possible, with warning
messages popping at the bottom, not all there at the same time. The idea: if
one MFD is target, the other is your flight." And of the two states: "I mean
really fighting [a] target versus flying around."

So FLIGHT draws one model three ways (`QwMfd.flightStep` picks the view):

- **Cruise.** The hull's outline from the game files in its shield faces:
  the SHIELDS page's own model (`shieldsModel`) and its own ring
  (`drawFaceRing`), so the two pages cannot disagree. Speed top left. Under
  it, **altitude and climb only where the game sends a height**: radar
  altitude near the ground, else `altitude` above sea level, which the protos
  say is "only set near a planet". In open space that room is the **quantum
  drive**, in any state the protos name (OFF, READY for IDLE, ALIGNING,
  TRAVELLING, COOLDOWN) with destination, distance and ETA when sent. There
  the QT line under the picture is left out, so the jump is said once; near a
  planet the line is drawn as before. Shield level and each face (F, B, L, R),
  hull, decoys and noise down the right. Boost, hydrogen, quantum fuel and G
  (with its peak) along the foot. The heading is printed over the ring when
  the frame carries one, except in a fight, when that line says why.
- **Fight.** The same places. The ring grows from 62 to 76 and its arcs
  thicken, quantum fuel gives its cell to the guns ready (`3/4`), and the top
  says why: `FIGHT · LOCK`, `MISSILE`, `HIT`, `SHIELDS HIT` or `HULL HIT`.
- **Landing.** The dial-and-tape picture FLIGHT has drawn since 1.2.84, with
  GEAR UP when low, unchanged. It is the right picture for an approach, and
  it keeps the log radar tape, the V/S bar and the G dial within reach, which
  the packed page has no room for.

**What makes it a fight.** Only evidence of an engagement:
- a lock read off the screen, the same one Follow the action and the Target
  card use (`live.status.combat.target`);
- the MISL or HIT lamp lit (MINOR or MAJOR, steady or flashing);
- the shield level 3 points below its recent best while the generators are on
  (`SHIELD_DROP`). The best follows a recharge up, so a slow drain is caught
  as surely as one big hit, and shields switched off are not a fight;
- the hull half a point below its own (`HULL_DROP`). A collision takes hull
  too, and the stream does not say what did the damage, so a scrape counts.

Gunnery, missile or turret operator mode alone does **not** count: that is
the deck's combat situation, and with nothing locked and nothing hitting it is
still flying around. The fight starts on the first frame of evidence and ends
**20 s** after the last (`FIGHT_QUIET`, the Target card's `TARGET_POP_RETURN`),
so a lock lost for a second in a turn does not flip the page. The landing view
outranks a fight, as the follow rule already did ("a fight on the approach is
a landing"), and holds for **5 s** after the approach stops counting
(`LANDING_HOLD`), because a hover over the pad crosses the climb threshold back
and forth. Another ship starts afresh. The view changes what the page shows,
never which page is up: "fewer switches" stands.

**The lamps at the foot.** Only the lit ones, named in words (MISSILE, HIT,
PROXIMITY, SHIELDS, THRUSTERS, POWER, COOLING, QUANTUM, WEAPONS, RADAR),
warnings before cautions, flashing before steady, then by what threatens the
ship soonest. A warning is a filled red box, a caution an amber outline, and
a lamp the game flashes has a second frame inside as well as blinking, so the
state reads by shape without colour and without motion. Four fit; past four,
three and `+n MORE`. With nothing lit the band says `NO CAUTION OR WARNING`,
adding how many lamps were not sent. With no lamp sent it says `WARNING LAMPS
NOT SENT`. proto3 leaves UNSPECIFIED out, so a missing lamp is never drawn as
lit or off. PROXIMITY left the chips at the top, where it had been since
1.2.77; it would otherwise be said twice. GEAR UP and CS n stay there: they are
not lamps.

**Steady cautions are said quietly (1.4.25).** On the first real 5.0 evening
(2026-12-19) a lamp was lit in 89% of in-ship frames, so the band popped
almost all the time: weapons MINOR_ON stood in 6 runs, median 151 s and
longest 549 s, shields MINOR_ON in 8, median 96 s. A steady caution
(MINOR_ON) now pops for its first ten seconds (`CAUTION_NEWS`) and then leaves
the boxes for the band's quiet line, `STEADY · WEAPONS · SHIELDS`, shown when
nothing else is lit. A warning (MAJOR) and anything flashing always pop, and a
lamp that changes state is news again. Said quietly rather than dropped,
because the stream does not say why weapons stood for nine minutes and a
pilot who looks should still find it. The time each lamp took its state is
kept in `flightStep`'s memory, which FLIGHT, the cockpit display and the Now
page each already step, so the band, the display's chips and the Now strip
(which says "Steady caution: Shields, Weapons" and outlines those lamps
instead of filling them) follow one rule from one function, `flightAlerts`.
The routine cautions never made a fight: MISL and HIT, the lamps that do,
stayed NOMINAL in all 31,799 in-ship frames.

**FLIGHT and POWER.** FLIGHT now repeats POWER's fuel and countermeasures and
SHIELDS' faces, deliberately: it is the page left up, and the other two are
the detail a pilot opens when they need it (POWER's switches and pips and its
ten-lamp strip, SHIELDS' presses and top and bottom). POWER and SHIELDS are
unchanged.

**Look.** Still, and crisp (1.3.72): no pitch or roll, which the stream does
not send, no streaks or glow, and the faces' 1.4.15 drop-shadow is off on this
page. A moving picture was the Now panel's choice on a large screen; on a frame
this size a still page reads faster. The picture takes whatever height the
frame has left, as LOADOUT does, so lit lamps never make the page scroll.

The dashboard's console reads the same model with a `flightStep` memory of its
own (`stepFlightFocus` in app.js), using the Target card's lock.

**Also fixed.** On foot, FLIGHT's blank switch positions still drew their "on"
box, empty, when the ship last reported a switch on. A blank switch now lights
nothing.

Checked on a test copy against the stand-in game at a 760 px window, with
values held from its control port: open space at 780 m/s with the drive
READY; a jump to Hurston (TRAVELLING, 18.60 Gm, ETA 2:14, no line under the
picture); near a planet at 1.40 km radar altitude, climbing 3.2, heading 284;
a caution and a warning lit (SHIELDS, COOLING); a fight on HIT with front 18
red and right 31 amber, hull 64; four lit and then six lit (`+3 MORE`); the
approach at 62 m with gear up, then with gear down; on foot (BODY). Nothing
overlapped. The Instruments card and the Telemetry page were checked the same
way.

Tests: `MfdFlightPackedTests` (what makes a fight and how long it holds; the
approach held over a hover; lamp order and not-sent; the model's shared faces;
each view drawn), with `MfdFlightTests`, `MfdPowerTests` and `Mfd50Tests`
moved to the new page.

**Not seen against the real game:** any 5.0 field here, including whether
`heading` stops in open space as on 4.10, whether `altitude` is really absent
there, and how fast a real hit moves `shields.level`. The 3-point and
half-point thresholds are judgement, not measurement. An empty hydrogen tank
and a heading of exactly 0 are both zeros, which proto3 does not send, so they
show as no bar and no heading.

### Pips off the game's power screen (1.3.53)

Game telemetry says whether each system has power and never how many pips it
has, and the game's action list cannot set them. On 2026-12-18 Nicolas asked
for them on the MFD anyway, read off the screen, and made them the exception
to "only what the game sends" - for pips alone, and labelled as read off the
screen. Everything about the reading is in
[screen-insight.md](screen-insight.md#the-power-screens-pips-1353).

Under the ship on POWER, one line:
`PIPS  WPN ■■■■■□□□□□ 5/10  THR OFF  SHD ■■■■□ 4/5  OUT 3/24  off the screen`.
A box a pip the column has room for, lit as the game lights them; a system
with no pips is OFF in amber; OUT is the OUTPUT box's two figures as printed,
not interpreted. Older than five seconds the line greys and says how old and
why the latest look found nothing - the screen moved, or it is not where it
was marked - rather than show the last pips as now. A ship with no mark gets
a pointer to Log → Read from the game; with screen reading off there is no
line. It is drawn on the telemetry message too: the pips do not need it.

The live feed is polled while POWER is up, as it is for the screen pages.
Rendered on the MFD page against a stubbed feed: fresh under the ship
picture, greyed at 7 s, and "waiting for the power screen" against a server
with a mark and no game.

### LOADOUT and MSL, the stores pages (1.3.60)

WEAPONS lists the guns; LOADOUT draws them on the ship and MSL draws the
missile racks, the way an F/A-18's stores page draws its stations. They are
two pages rather than one so neither crowds the other: a Hornet's two guns and
two racks fit one page, but a gunship's eight guns and six racks would not. The ship is your own hull from straight above,
drawn as a flat planform with a glowing outline, read from the install's model
by the 3D view (`viewer3d.js` `mountLoadout`). Each station is a numbered box
round it, numbered left to right as the jet's are, with a line to where the
station actually sits. The positions come from the model's own hardpoint
nodes, projected through the same camera the planform was drawn with. Checked
on the Hornet F7C Mk II: its two wing gimbals and two quad racks land on the
wing roots and under the fuselage.

Each gun box gives a short name (REVENANT, M4A, MARKSMAN I: the game's name
without the kind word), its size and its state: RDY green, PWR amber, OFF dim.
The weapon group's stations are boxed bright. On MSL a rack gives its
missiles and their size (4× S1), not the rack's (S3), and each missile is
marked as a dot where it hangs.

What it will not make up:

- **The stream names guns, never ports.** A gun goes to the model's ports of
  its own class. Guns of one class share a state: alike, each box shows it;
  differing, each shows the count (1/2 RDY), because the stream never says
  which gun is which.
- **A gun you swapped** goes to a leftover port of its size and says BY SIZE.
  One with no port of its class or size is listed under the picture as NOT ON
  MODEL.
- **A model gun the stream does not list** is drawn dashed, NOT LISTED. Most
  often that is a manned turret's gun, which is not yours to fire.
- **Missiles are the fit, never a count.** The stream sends nothing about
  missiles, so rack boxes say FIT, and the foot says MSL n FIT.
- **No model** (no install, or no WebGL) leaves the page saying so and
  pointing to WEAPONS, which lists the same guns.

The planform is still once drawn: the view only renders again when the frame
is resized. A redraw of the page keeps the same canvas, so a telemetry frame
never costs a new GPU context.

The fifth right button steps WEAPONS → LOADOUT → MSL → WEAPONS, and both
stores pages keep WEAPONS' switches down the left. Both use one model, so
stepping between them is instant.

The drawing takes whatever height the page has left rather than a height of
its own, so neither page scrolls at any panel size: checked at 560, 480 and
360 px. The station boxes are laid out in that space. Across every MFD page at
those three sizes, only FEED and CREW scroll, and both are lists longer than
any panel, paged with UP and DOWN.

Live itself scrolled until 1.3.61: with six entries in 1.3.59 and eight in
1.3.60, the legends past the fifth wrapped onto a second row, and the lines
under them ran 103 px (six) and 168 px (eight) past a 560 px panel. A menu
with more than five entries now keeps its legends on one row under their
short names, with tighter lines, and fits at 560, 480 and 360 px.

### QUANTUM, the jump on the other frame (1.4.65)

"When we enter quantum the MFD would switch to a source to destination window
on the left, with a bar from source to destination and a more clearly seen
timer" (Nicolas, 2026-12-29), then "a specific quantum travel page". Live's
fourth button. Two windows, FROM and TO; the ship on a bar between them at the
share of the distance covered; the time to go in figures larger than anything
else on the glass. Lining up shows the spool and calibration instead of the
bar; the end says ARRIVED and how long the jump took, or STOPPED SHORT.

What the stream gives and what it does not, from his evening of 2026-12-28
(`telemetry-20261228-223521.qwtel`, 195,637 frames):

- **ETA and distance left come in every frame**: 31,101 changes of
  `eta_seconds` over the evening, so the clock and the bar move smoothly.
- **Where the jump began is never sent**, and in flight the pilot's location
  shrinks to the system: a jump from the Stanton Gateway read "Nyx System"
  five seconds in. The server keeps it (`TelemetryQuantumLeg`): the place last
  seen before the drive spooled, or open space when the location named only
  the system and its star.
- **A destination can be missing.** The 04:06 jump to the Nyx Gateway came
  with none; the location on arrival names it, within twenty seconds. Short
  hops near Nyx I of 20-40 s came unnamed and stay "Not named".
- **The bar is distance, not time.** The drive is slow at both ends, so time
  would run ahead of the ship. The whole is the largest distance seen this
  jump.

Replayed through the tracker, that evening reads as twenty jumps, two given up
short (04:16 with 138 s still to go, 05:45 twenty-five seconds into a 100 s jump), each with where it
began.

It turns the frame that does **not** follow the fight - the left on his pair -
so a lock in flight and the jump never pull at one glass, and with Follow the
action off it turns nothing. A jump has to be ten seconds or more
(`QT_SWITCH_FROM`): a two-second hop across a pad would turn the page and back
before it could be read. It is on out of the box (*Quantum travel* in setup's
ticks), waits one second, stays eight seconds after arriving
(`QT_ARRIVED_SHOW`) and then gives the page back; pressing away keeps the
pilot's page for the rest of the jump, as for any reason. The left column's
first button is quantum mode (`v_toggle_qdrive_engagement`), pressed as a key,
because the game's own action list does not cover it.

### FINISH, the whole plan from the glass (1.4.67)

"Plan in the MFD don't allow us to close all plan" (Nicolas, 2026-12-29). DONE
ticks one line at a time; ending the plan needed the dashboard's Finish. PLAN's
fourth right button is now FINISH: one press asks *Finish the whole plan?*, a
second ends it through the same `/api/trips/{id}/finish` the dashboard uses,
and any other button stands it down. It is armed against the plan's id, so a
plan swapped between the two presses re-arms rather than ending the new one.
Itinerary's Resume brings a finished plan back. Dimmed with no plan tracked
and off the PLAN page.

## The look

The placement editor loads `app.css`, the dashboard's own stylesheet, and adds
only what is unique to dropping rectangles onto monitors. It had grown a palette
and a typeface of its own, which is the failure this arrangement prevents
happening twice: one stylesheet, one set of tokens, no second look for the same
product.

`mfd.css` copies app.css's `:root` values rather than linking it. The instrument
is 480 px square and two of them are up the whole time, so pulling 130 KB of
nav, table and map styling into each one to read six colours out of it is the
wrong trade - but that means **those values have to be kept in step with
app.css by hand**. The instrument sits on the same cyan HUD palette as
everything else. A phosphor green is what a real F-16 MFD does, and beside this
app's own screens it read as a different program.

### Crisp, not hazy (1.3.72)

"are our mfd live now bit hazy did we give it a glow" (Nicolas, 2026-12-19).
We had: 1.3.59 put a cyan drop-shadow or text-shadow under the big figures,
the gauge arcs and fills, the needles, the status words, the bezel legends and
their icons, the menu icons and the title, and a 4cqmin halo round the screen.
Each blur was the colour of what it sat under, so the whole frame read as soft
focus. Those are gone. What still glows means something: a switch that is on
(green), a caution (amber), danger and a hostile target (red), lit caution
lamps, the live dot and the game's answer on a pressed legend. The stores
page's ship keeps its 1px outline, which is drawn with drop-shadows but is the
outline, not a haze. Rendered on the bench before and after: the same page,
sharper figures, needle and arc, nothing moved.

**The glows inside the pages (1.4.36).** 1.4.23 took the halo off the lit
legends; what still blurred was inside the pages, because 1.3.72 had cleaned
`mfd.css` and not `mfd-draw.css`, which draws every gauge and is shared with
the cockpit display. Found and removed, 34 in all:

- `mfd-draw.css` (22): every gauge arc, caution arc and danger arc; the
  caution fill; the shield bubble when on; the engine flame; a gun ready on
  the ship picture; the face hit last; the shield face levels (three); the
  hostile target's needle and range arc; the HOSTILE chip; the three hull
  segments; the quantum route and the next node; the mining window's in and
  above zones; a lit diamond; POWER's gun-row lamp.
- `mfd.css` (12): the caution panel's amber and red halos (and an older red
  one under them); the status line's amber warning pill; the hostile target
  shape; the voice callout card's 40 px inner glow and the strip's 18 px one;
  the live dot's halo; the stores page's selected group and ready hardpoints;
  the hostile render and 3D model, whose 6 and 10 px red blur became a crisp
  1px red outline, the way the stores page outlines its ship, since on a
  picture in the game's own colours the ring is the only thing saying hostile.
- `display.css` had none of its own: three `filter: none` overrides that
  only undid `mfd-draw.css` went with them, and its alert boxes were already
  inset lines.

No meaning rode on a blur alone. A lit lamp is its amber or red fill and its
border, and a flashing one blinks once a second (`qw-lamp-flash`); a hostile
target is red in the chip, needle, arc and shape; a ready gun or hardpoint is
filled green; an active route dashes and moves; the shield bubble is solid
and filled when on, dashed when off. `StylesheetTests` now fails on a
`drop-shadow` over 1px, a `text-shadow`, a `blur()` filter or an outer
`box-shadow` with a blur in `mfd.css`, `mfd-draw.css` or `display.css`.

Kept, and why: the glass's own lighting (the page's top tint, the dark inset
vignette, the faint grid and the body's backdrop), which sits under no symbol;
the 1px edges drawn with inset shadows (lit legends, the selected key's bar,
the hero reading's bar, the lamps' top line); the stores ship's 1px outline;
the 380 ms blur a page fades in with when it changes (`mfd.js`), which is
gone before it can be read; the cockpit display's motion (`#motion` streaks,
engine glow and boost flare), which is the Now page's motion effect, not a
reading. Rendered on the bench before and after at the same paused moments
(hits at 84 s, the lock at 76 s, space at 68 s, and a hostile lock put on the
page): FLIGHT, POWER, SHIELDS, WEAPONS, LOADOUT, MSL, TARGET, NAV, MAP and
STATUS.

### Depth, and the game's answer on the legend (1.3.59)

A layer at the end of `mfd.css` gives the frame depth without moving
anything: a glass panel lit from above with corner brackets, legends drawn as
keycaps, a switch that is on lit green instead of a bare outline, gauges with a
gradient (`#qw-arc` in `mfd.html`) and a glow, and caution lamps that look
lit. The layout, class names and sizes are the ones above, so every placement
test still holds. It is scoped to the frame; the guns in the dashboard's
*All readings* keep a plain look. Colours keep their meaning: cyan a reading, green on,
amber a caution, red now. Danger readings beat once a second.

Two behaviours came with it:

- **A lamp the game flashes flashes** (`MAJOR_FLASHING`, `MINOR_FLASHING`),
  once a second. Before, it was drawn the same as a steady one.
- **The legend that was pressed shows the game's answer** for 1.4 s: green
  GAME when it ran the action, amber with the reason in a word (NOT HERE,
  BLOCKED, TOO SOON, from `word` in the answer to `/api/game/press`) when it
  said no. The line at the foot of the screen still says it in full. A press
  that went by key shows nothing on the legend; the key's flash is the answer.

Reduced motion turns all of the movement off, as before.

## Verification

Verified on 2026-09-09:

- Release build of the Overlay succeeds. The server reports its existing
  unused `Owned` local-function warning.
- The full solution test run passed: 1,096 core/data tests, 498 web tests and
  6 OCR tests. After narrowing the HUD pages, the expanded web suite passed
  with 500 tests.
- Headless Chrome checks passed for page buttons, the task's SCU unit,
  pointer dragging, independent monitors, assignment swapping, preview
  updates and save messages. Screenshots were inspected at 480 × 480 and
  220 × 220 for the MFD and 1100 × 850 and 760 × 640 for setup. Save and
  preview actions remain visible at the minimum setup size.
- An offscreen native WebView run against a separate server with generated
  logs detected three monitors and both F16 MFD 1 and F16 MFD 2. It verified
  the monitor message, save-message round trip, and a requested 480 × 500
  native window at (-9975, 35) against `GetWindowRect`.
- Native lifecycle checks passed for preview, cancellation, enable, disable
  and saved-layout reload in an isolated data directory.

The native run exposed a negative result worth retaining: `joyGetDevCapsW`
returned **Microsoft PC-joystick driver** for every occupied slot on this
machine. Matching that field alone detected no Cougars. Resolving the slot's
OEM registry entry produced the actual MFD names and detected both devices.

**The winmm reader itself had to go (0.18.20).** Plugging in a USB device could
close the app. Five crash dumps between 2026-10-15 and 2026-10-19 stop in the
same place: `winmm!joyGetDevCapsW` → `dinput!CJoyCfg_GetConfig` →
`dinput!DIHid_BuildHidList`, reallocating DirectInput's own HID list after the
device set changed. Four ended as heap corruption (`c0000374`), one as an
access violation. That is Windows code corrupting its own buffer, which no
managed `catch` can stand between, and every joystick call through winmm
reaches it once a device has come or gone. The reader now uses Raw Input,
which does not load DirectInput. On 2026-10-19 Raw Input listed this desk's
six controllers. Both MFDs report as **game pads** (usage 5), not joysticks
like the Warthog, so registering for joysticks alone would have found neither.
Their HID product strings read `F16 MFD 1` and `F16 MFD 2`, the same names the
OEM registry entry gave.

**Keycaps taken back off (1.3.63).** 1.3.59 framed every legend as a rounded
keycap. Beside a Cougar's own buttons that drew a button next to each real one,
and Nicolas found that the rounded squares clashed. The legends are words by the
bezel again. A box appears only when it means something: on (square, green),
moving (square, amber), cued (square, cyan). The page you are on gets a lit
bar facing the screen, and the annunciator lamps inside are square.

### The Act, Cargo and Contract pages, and the button map

Verified on 2026-09-09, against two servers: one on a copy of this install's
real data, one on a generated install so the counters and journal had something
in them.

- All three suites pass: 1,105 core/data tests, 511 web tests, 6 OCR tests.
  `Quantumwake.Cli` against the real corpus reports **0 unmatched known tags**.
- Headless Chrome drove the real page against the real server. Act listed the
  two outstanding instructions at Baijini Point from a tracked plan, moved its
  cursor, armed on **DONE** and stood down again on any other button. The
  second **DONE** posted
  `/api/trips/778bd611/stops/86f33f3a/actions/73efdfb7/toggle` - the right trip,
  stop and instruction. That exact request was then sent for real: HTTP 200, and
  the briefing dropped the instruction from its outstanding list.
- Cargo read "96 SCU across 2 stops · planned, not detected" from the plan, and
  "Sold 80 SCU · Admin lt base g · 132,509 aUEC" with its capture time from the
  parsed logs, over "The game logs no cargo hold". With neither, it says which
  one is missing rather than showing a zero.
- Contract read a real parsed contract and said "The journal reported no
  objective steps for this one" rather than "0 of 0".
- The setup editor round-tripped a profile through the host message channel: a
  rocker press lit row 21, binding it saved `"21": "bright-up"`, clearing button
  8 removed the key rather than restoring its default, and **Restore defaults**
  posted `buttons: null`. A profile delivered from the host relabelled the frame
  live - OSB 1 read `CNTRCT`, unmapped buttons went to `—` and disabled.
- Rendered at 220 × 220, the minimum panel, inside an iframe. Headless Chrome
  will not open a window narrower than about 500 px on this machine, so a
  `--window-size=220,220` screenshot is a crop of a 500-wide page and looks like
  a broken layout when nothing is wrong. Frame it instead.

### The backdrop

Verified on 2026-09-09, with an offscreen native run: an `MfdBlackout` covering
a monitor placed at (-9000, 40), so nothing appeared on any real screen.

- `GetWindowRect` returned the requested `-9000,40 1920x1080`, and
  `GetWindowRgnBox` the full 1920 × 1080 the region spans.
- `WindowFromPoint` answered the backdrop everywhere except inside the two
  openings - including the gap between them, and one pixel outside an opening's
  corner while one pixel inside was clear. The holes are exact, and they are
  holes to the mouse as well as to the eye.
- Moving a panel moved its hole: the old opening came back under the backdrop
  and the new one was clear.
- The setup editor round-tripped the switch: only the monitor carrying panels
  drew as blacked, never the desk monitor beside it, and saving carried
  `blackout` both ways.

**The negative result from this round:** `ContractRecord.Accepted` is never set
by anything. Filtering on it - which both this page and
`LibraryBeliefs.OpenContractsAt` did - returns an empty list for every session
ever recorded, which is why the first live run found no contracts in a log
carrying 24 acceptance toasts. The acceptance toast and the objective marker
name a contract in two vocabularies that do not join, so nothing ever fills it
in. Being in the list is already what "taken" means: the game raises an
objective marker for a mission in the journal. Both call sites now say so, and
the field carries a warning rather than being removed, since dropping it would
retire every cached session to change nothing that is stored.

That bug was also reaching the screenshot cross-check: the mobiGlas Contracts
app was compared against a permanently empty list, so a photograph of five
accepted contracts read "the tab says 5, the logs say 0" and filed all five as
"on screen but not in the logs".

### Menu redesign verification

The fixture browser harness is `tests/mfd-hud.browser.cjs`. Run it with Node
and an installed Chrome, passing an output directory for screenshots. It serves
only fixture data and intercepts writes. The run checked 40 screen/size
combinations at 220 and 480 pixels, plus wide panels and enlarged text. It
checks menu parents, native button messages, custom maps, overview/details,
task confirmation guards and independent saved navigation for both panels.

Screenshots caught clipped menu tiles at enlarged text and in a wide panel;
tile sizing now follows the shorter panel dimension and drops secondary hints
when space is tight. The small map originally left almost no room for its text;
map and readings now share the same scroll area.

Physical button presses while the game has focus, frame alignment, and
mixed-DPI monitor behavior still need a cockpit run. The native checks read
device state but did not synthesize a physical press or change the game. The
four rockers cannot be given defaults until that run says which number each
one reports.

### FLIGHT and POWER against his own flying (1.2.91)

On 2026-11-30 two of his 2026-11-29 evening recordings were replayed on the
test bench, with a copy of his `actionmaps.xml`, and the pages were rendered
from them. The game was not running.

- **Take-off** (piece 045, MISC Hull B): the gear starts retracting at 59 s.
  At 59.5 s FLIGHT showed 7 m/s, R-ALT 13 m, V/S +0.0 and G 1.0.
  - The +0.0 is right. The stream's `vertical_speed_indicator` read 0.013
    there. The radar altitude jumped from 5.5 to 12.5 m in one second because
    the pad edge passed underneath, not because the ship climbed.
  - Earlier in the same piece, V/S and speed carry the same figure (0.303 at
    50 s, 1.157 at 55 s): a straight vertical lift.
- **Landing** (piece 052): gear DEPLOYING at 57 s, PROX at MAJOR, G 0.1.
  - Radar altitude was the "no reading" maximum (3.4 × 10^38) throughout,
    so the tape says NO GROUND and V/S shows a dash, as designed.
- **POWER at take-off:** hydrogen 98 %, boost 100 %, 48 decoys and 5 noise.
  Lamps SHLD MINOR and PROX MAJOR, ENG on, weapons 2/2.
- **What the pictures showed about his profile.** 7 of the 10 FLIGHT switches
  sit on Cougar 1 buttons that Star Citizen reads itself, for other actions:
  - GEAR on button 1 is Toggle Docking Camera; DCPL on 4 is Hail Target.
  - G-SAFE, ESP, LIMIT and NIGHT VIS on 20, 19, 18 and 16 are weapons power
    off and on and shields power off and on.
  - PROX on 17 is Jump Drive - Request Jump.

  Those buttons are drawn amber and show no state. That is right: a GEAR
  legend lit by the gear's state, on a button that opens the docking camera,
  would mislead. Until **MFD setup → Free your Cougar buttons** moves those
  bindings to the keyboard, the pages are mostly instruments. The gear
  deploying at 57 s showed nowhere on FLIGHT.
