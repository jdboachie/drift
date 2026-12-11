# Drift design rules

Rules learned from building Drift, each with why. Read before building or changing UI.

## Components

- **Build from the shared pieces; never copy one.** Before writing a panel, row, card or style, look for it here:
  - `Views/`: the window's regions (caption bar, toolbar, address bar, command bar, switcher, Library, downloads peek, mini player, meeting notice, crash card, drag ghosts). A new region is a view of its own, with an `Owner` the window sets; its handlers stay in the window's code.
  - `Controls/`: what's used in more than one place. A tab's row (`TabRowView`), an Essential's tile, a folder's header, a page's card (`PageCardView`, also Peek's), a Profile's sidebar (`ProfilePageView`), handle and divider, settings rows and groups (`SettingsRow` in a `SettingsGroup`), a setting chosen by pictures (`PictureChoice`, as Dia shows its layouts; its pictures drawn with `PictureTabStyle` and `PictureGroupStyle`), `Toast`, `HoverCard`. A control in a list's row finds its window with `MainWindow.Of(this)`.
  - `Styles/`: colours (`Colors.xaml`, a light and a dark value for each), text, buttons, settings, the sidebar's rows, and floating surfaces (`FloatingPanelStyle`: the hairline, fill and shadow every panel over the window has).

  A list's template in `MainWindow.xaml` is one element; a row with more is a control. A shadow comes from `FloatingPanelStyle`, `PageControlsPillStyle` or `PageCardView`, never one made on the spot. A colour that has to be written out (a button's `ButtonBackground` and the like, which won't take an alias) is one of Drift's own, in the same theme. Checked by `Drift.Tests/ComponentRulesTests.cs`.
  Why: the same panel, row and colours were written out again and again, and drifted apart; one place for each keeps them alike and `MainWindow.xaml` readable (it had grown to 2,546 lines).
  <!-- 2026-11-20: "i want us to componentize: resuable components for consistency and reducing repetition. also, to help break up the monstrous mainwindow.xaml" -->

## Surfaces

- **When building from an Arc, Dia or Zen reference, copy its layout and behaviour, never its icons or artwork.**
  Icons come from Drift's own set: Segoe Fluent glyphs (`SymbolThemeFontFamily`), or Drift's Ionicons font (`Ui.IconFont`).
  Why: Drift has its own visual identity; copied icons clash with it and aren't ours to use.
  <!-- 2026-11-17: "oh no i didn't want you to copy the icons?? use our own icons please" -->

- **An icon's everyday meaning must match its action. Never reuse a glyph that already means something else.**
  + means add; a box with an arrow means share or pop out. (Replace page uses a pencil, E70F.)
  Why: people read the icon before the tooltip, so a wrong one misleads.
  <!-- 2026-11-17: "the replace page icon looks like a share or pop out icon" · "replace page with a plus icon?? nah figure out something else" -->

- **Anything grouping tabs in the sidebar (tab groups, splits) uses one card: `DriftFolderCardBrush`, a `DriftFolderCardBorderBrush` hairline, corner radius 10.** Tab groups are what folders were, designed exactly as they were ("tab groups are designed the exact same way as folders"), pinned with the pinned tabs or unpinned above the others ("they behave like folders except you can have them unpinned").
  A folder's card shows only while it's open; closed, it's a plain row. A split's shows always, in front or not, one under another or side by side, since it's what makes the pages read as one tab (the user, 2026-11-24, of side by side without it: "the horizontal split view tab doesn't have the folder background").
  Why: one card style makes groups read alike; a card on a closed group is noise.
  <!-- 2026-11-17: "the split view should have the same card treatment as the folders - just the color and border" · "the split row when it isn't open shouldn't have that folder-card treatment" -->
- **A split's pages sit one under another in the sidebar, each a full tab row (38 tall), the left page on top, as Search Browser's do.**
  Settings › Tabs › Split View tabs, a choice by pictures: Vertical (this, the default) or Horizontal, side by side in one row as they are on screen, each filling its share (the layout before 2026-11-24). Both stay: it's a setting, not a choice made for you. Settings words are plain: the options say "Vertical" and "Horizontal", not sentences.
  <!-- 2026-11-24: "the split view thing should be a setting" · "use "horizontal" and "vertical". be simple silly" -->
  <!-- 2026-11-24: "lets make split tabs's tab vertical instead of horizontal (like in the searchbrowser screenshot)" · asked whether a split in the background keeps its card: "it should get the box" -->

- **Essentials tiles are 48 tall with the folder cards' corner radius, 10.** Their placeholder, drop zone and drag ghost match.
- **Every row of Essentials fills the sidebar's width.** A short last row shares it too, so its tiles come out wider (five across three: three, then two at half the width each), never a row with a gap at its end. A tile moving between rows springs to its new width as well as its place.
  Why: the sidebar's big shapes should share one roundness.
  <!-- 2026-11-23: "the essentials should be as rounded as the folder cards" · "and slightly bigger" -->

- **In a group, the item in front is marked with the normal selected-tab card (`SplitFrontCardStyle`: `DriftSelectedBrush`, `DriftSelectedEdgeBrush`, radius 8) on the group's card. Never a faint tint.**
  Why: you must be able to tell at a glance which one is active.
  <!-- 2026-11-17: "i can't tell which split is active by looking at the tab. look at how arc (or zen) does it" -->

- **The integrations' hover cards (mail, calendar) are Arc's since its Sept 2023 redesign: no header, the content from edge to edge, and + floating round over the bottom-right corner (`HoverCard`).**
  Emails: sender and age, the subject on one line, the start of it on up to two, a hairline between each two. Meetings: the hour grid, each meeting only its name, on a tint of the accent.
  Why: the card had copied Arc's 2022 one (a tinted header with the site's icon, a title and a square +), which Arc had since replaced.
  <!-- 2026-11-23: "it seems our integration's popover may be based on arc's old version. can you confirm by researching what the latest version looked like? then make ours conform." -->

- **The next meeting is a row at the foot of the sidebar, above the mini player, that grows into a card the same way the mini player does (`MeetingCardView`, `MeetingCard.cs`; its rules in `Core/MeetingBar.cs`).** From up to an hour before: the meeting's name and a countdown ("8m") on the calendar's accent tint (`DriftCalendarEventBrush`). Hovered, or by itself from ten minutes before (and then it stays open), it opens into a card, WinUI's own (`CardBackgroundFillColorDefaultBrush` with a `CardStrokeColorDefaultBrush` hairline, as Settings' rows are), the row's tint fading out as it does (left under the card, the tint turned it peach): each line has its icon in the calendar icon's column (a clock beside "In 8 min" in the accent over "2:00 – 2:30 PM" in grey, never the two joined by a "·"; a camera beside the call's name; people beside their faces and "6 people"), with Join once it can be joined. ⌄ at its corner collapses it back to the row; × closes it; either way it's back, open, with Join five minutes before. The mini player growing pushes it up; neither covers the other. Join is the card's alone: the calendar's tile (or pinned row) shows only its countdown. The reminder a minute before (`MeetingNoticeView`) comes only when the card can't be seen: the sidebar hidden, the Library in its place, or the card closed. Arc had nothing like it (only the countdown on the calendar's favicon, which Drift's tile keeps); the user found that countdown too easy to miss.
  Why: a meeting about to start has to be seen without hovering anything; the row is always there, and the card comes to you when it matters.
  <!-- 2026-11-26: "i have a meeting in 46 minutes but its difficult to see" · chosen from three rounds of prototypes: "Opens itself", "it should be collapsible as well closable", "stacked. two buttons. the push is fine", "icon column" · on the reminder only when the card can't be seen, and the tile without Join: "yes." · "i don't like the design of the expanded card… use winui3's styling", then "card" over flyout and accent -->

- **Profiles are Dia's, laid out as Arc's Spaces: there are no Spaces, only Profiles, each its own sidebar and its own data. The Profile's name heads its tabs, under its own Essentials, and its icons sit between the Library button and + at the foot of the sidebar.** The one you're on is drawn full; a Profile with no icon of its own is a dot (two globes side by side can't be told apart). With more than there's room for, they fit as Zen's Spaces do (`ProfileOrder.Switcher`): the icons shrink to share the room, down to half their size, each a whole number of pixels; past that, every Profile but one is a small dot, without a hover fill, and only the one under the pointer, or else the one you're on, shows its icon, shrinking into a dot and back in 150ms. The row never runs under the Library button or +. Creating one takes the sidebar's place, as Arc's Create a Space does, without Arc's picture. Switching pages, as Arc's and Zen's sidebars do: every Profile has its own live sidebar (`ProfilePageView`), Essentials and all, side by side a 16px gap apart, cut off at the sidebar's edges, never drawn over the page. What slides in is that Profile's real sidebar, never a picture of it ("it should feel as natural as sliding a piece of paper across a table. why tf are we using a picture?"); its Essentials slide with it ("the essentials are supposed to move along with the sidebar as i swipe"). A swipe moves them with the fingers, 1:1, on the compositor, the next Profile coming in beside the one you're on at full strength (nothing fades); a click, Ctrl+1–9 or a mouse button slides the same way, at rest in about 160ms. Past the first or last Profile the sidebar stays put: no rubber band (the user tried one and didn't like it). The selected tab doesn't animate.
  <!-- 2026-11-26: "i think we should unify spaces and profiles. and just call it profiles. like how dia and safari do it" · "no more 'Space' just Profile" -->
  <!-- 2026-11-27: "can't see profile icons in the sidebar footer when the profiles > 4. check how arc and zen handle this" · "refine the profile icons the way zen does it" (read from Zen's ZenSpaceManager.mjs onWindowResize and zen-workspaces.css [icons-overflow]) -->
  Why: the user asked for Arc's latest Spaces, copied; its layout and words were read from Arc for Windows 1.133, and its paging recorded frame by frame against it (the first slide drew over the page, faded, left the sidebar empty, then popped the next Space in nearly finished).
  <!-- 2026-11-24: "lets work on spaces ... see how arc did it (in the latest one) and copy it" · "go ahead with the paging rework. also, lets add rubber banding between the boundaries to its clear" · then "remove the rubber banding... i don't like your implementation" -->

- **A row in the sidebar's flow that opens into a card (the meeting card, and any later one like it) switches from its tint to WinUI's Card brushes (`CardBackgroundFillColorDefaultBrush` with a `CardStrokeColorDefaultBrush` hairline), the tint fading out as it opens. An open card is never left on an accent tint.** Panels floating over the window keep `FloatingPanelStyle`.
  Why: "use winui3's styling"; a tint left under the card turned it peach.
  <!-- 2026-11-26: "i don't like the design of the expanded card… use winui3's styling. i'm just referring to the color of the card itself", then "card" over flyout and accent · generalized with "write all" -->
- **The mini player is the folders' and splits' see-through card (`FolderCardStyle`, a hairline, radius 10), as a bar and opened alike. It has no tint, and nothing solid fades in under it as it opens.** The tabs it would cover are cut off above it, so only the sidebar shows through.
  Why: it sits among the tab groups' cards and should read as one of them; the solid selected-tab plate it opened into looked like a different thing.
  <!-- 2026-11-30: "the miniplayer should be given teh glass treatment that folders and split tabs have (even when opened" -->
- **A floating video is in Drift's own player (`Pip.cs`, `PlayerScript`), laid out as the "PiP the way it had to be" concept's: the whole video dimmed evenly (40% black) under the controls; Close alone in the top-left corner, the sound and Back to tab (`BackToWindow`, E73F) in the top-right; back 10 seconds, play or pause and forward 10 seconds in the middle, sized 44, 64 and 44 (smaller in a short player); along the bottom, as far in as the corners' buttons, a capsule with the time so far at its left end, the scrubber (with its dot on hover) and the time left, "−0:29", at its right, both times the same dim grey at 11px. No site name. The window is always the video’s shape, resizing included. The controls are shown while the pointer's over it or the video's paused, and fade out 2.5 seconds after it stops. Its buttons (circles, 32px in the corners) and the capsule (32px tall) are see-through acrylic (blur, faint grain, hairline), tinted light or dark with Windows' mode, with white icons either way. The controls sit 10px in from the window's edges. No accent colour anywhere in it.** Chromium's own picture-in-picture window shows only where Drift's player is impossible: a video it can't draw (DRM), a page without Document Picture-in-Picture (http), or the player failing to open. Everything else, a site's own button and the right-click menu's item included, opens Drift's player. A site's own window, like X's or Meet's, is still the site's. The player's window is made ready ahead and stays hidden till its first picture is drawn: it never shows empty.
  Why: Chromium's window in WebView2 showed no controls at all, and X's player was the one to match. Solid acrylic discs looked heavy over video ("make it wayy more transparent").
  <!-- 2026-12-01: "twitter is able to show this pip which is so much nicer than ours", "no accent color in the pip. at all", "can we have circle buttons?", "acrylic, please", "theme aware too", "wayy more transparent", "move them in a bit", "i don't want to ever see the inbuilt pip. only the custom one. ever.", "show teh inbuilt one when and only when it is literally IMPOSSIBLE to show drift's pip instead", "our pip opening performance is bad" · 2026-12-07, from the concept's video on X: "for 12: use the BackToWindow glyph", "11: keep our dot", "everything else, go ahead and implement" (not its window: corners, frame, dragging anywhere; not its glass) -->

- **The page with no tab in front (a new Profile, or its last tab closed) lists what you can do, each with its keys, as quiet text, never buttons (`EmptyPageView`, `Core/EmptyPage.cs`).** "Open a tab" always; "Reopen closed tab" only while there's one to bring back. The labels are 14 in the secondary grey; the keys are the shared `Keycaps` (as in Settings › Shortcuts) and follow Settings. No icon above, and no tint: Drift's Profiles have no colour of their own.
  Why: opening a tab already lives on the sidebar's New Tab, + and the address box (one surface per action); the page's job is to teach the keys. No other browser shows a hint here (Arc and Zen leave the page blank, Chrome and Safari never let it empty), but a blank page gives nothing to someone who doesn't know the keys. A row greyed out for nothing to reopen would be faded text, so it's left out instead.
  <!-- 2026-11-27: "we need to redesign the empty state screen (Press Ctrl + T to open a tab)" · after research and three rounds of prototypes: "just the quiet version (from teh first prototypes). no profile icon above" · "should they be buttons tho (i'm leaning towards the first one)", then "go ahead" on quiet text -->

- **A shortcut is changed in a dialog of its own (`ShortcutDialog`): its name, its keys as large keycaps (`Keycaps`, large), ⌫ to leave it with none, Reset to its default, and Done (or Enter).** A key held shows pressed in and rises when let go (a face over a fixed base: only the face moves). Keys that can't be used stay where they are, red, with why above them, and Done is off till something usable is pressed, as PowerToys' and Raycast's recorders leave them; they shake once as they're refused, never again on key repeat. Nothing is kept till Done; Esc keeps nothing. Reset lives only in the dialog. Done is the Windows accent colour (`AccentButtonStyle`), not the reference's black. Settings › Shortcuts stays grouped as Tabs, Page, Library and Window.
  Why: the user's reference screenshot; on a refusal, "they should remain", checked against PowerToys' source (its keys' Invalid state) and Raycast's manual (keys highlight red), neither of which snaps back to the old keys.
  <!-- 2026-12-01: "changing/setting a shortcut should look like this: [screenshot]" · "do both 1 and 2" (shake, pressed keys) · "when the keys shake, they should remain... idk is this the pattern? i'm sure i'm wrong so check first" · "yes they should use windows accent color and no the current grouping is fine" -->

- **Settings › Privacy acts on one Profile at a time, as Arc's and Safari's clearing does.** With more than one Profile, a Profile choice (starting on the Profile on screen) sits above Clear browsing data and Site permissions, which follow it; any Profile's data can be cleared without a page of it open. Passwords and forms apply to every Profile, so they sit above the choice. Each Profile keeps its own history (`Core/HistoryBook.cs`): the address bar, site search and the Library show only the history of the Profile on screen, and deleting a Profile deletes its history.
  Why: Privacy only ever cleared the first Profile's data; the user chose a Profile picker over clearing all Profiles at once, and history per Profile, as Arc and Safari keep it.
  <!-- 2026-12-01: "next lets refine the privacy settings page" · picked "Pick a Profile" and "Yes, per Profile" -->

- **Dia's sidebar layout is an option: Settings › General › Layout, "Show back, forward and the address" In the sidebar (the default) or Above the page. Above the page, each page has a bar of its own inside its card, 40 tall, in the page's own colour (`PageBarView`, `PageBars.cs`, `Core/PageBar.cs`), a split's pages one each.** In it: the sidebar toggle (first page only), back, forward, reload, then the address as plain "site / title" text, centred on the bar and moved only as far as it must to keep clear of the buttons either side (a narrow split page, the window buttons), with copy link before it and site settings after it on hover, as Arc has them (they keep their place while hidden, so the address never moves, and site settings opens under its button, its tail pointing up at it, as Arc's has); at the right end the zoom and Private; the space either side dragging the window. The whole URL shows only in the command bar, selected, once the address is clicked, as in Arc: no tooltip, and nothing on hover. The window buttons end the last page's bar, square (40 by 40, the bar's height), close rounding off with the card's corner so its hover follows the page's curve ("the mmc controls should also be perfect squares and should flow with teh curvatureof the web view area"); the caption bar that slides down from the top edge doesn't come in this layout. The sidebar's top row keeps ⋯ and the account (the next rule), on the line of the bars' buttons. Hiding the sidebar keeps the bars. In this layout the page sits 4px in from the window's edges (8 otherwise), as Dia's all but fills its window, and its card's corners are the window's 8 less that inset, 4, so they run parallel to the window's ("the corner radii are not concentric (window and main web view)"); Peek's card, floating, keeps 6; a split page's dots sit on the top of its bar, the gap being too narrow for them, and their reach (which grows them and opens the page's buttons) stops at their bottom, since the address is right under them ("this thing now triggers wrongly"). Peek gets a bar of its own, as Dia's does: back, forward, reload, its address, then open as split, open as tab and close at the end, in place of the round buttons beside the card. The page's colour is read live from its top edge (any CSS colour, oklch included, read back as a pixel), in the same frame as the page changes it, and switches at once, never faded: a fade would show as a seam against the page. Changes within 50ms of each other (fast scrolling past coloured sections) are held till 50ms pass with no change, then the latest shows (100ms at first; "make it a bit more reactive"); slower scrolling follows as it goes ("if two changes happen consecutively within 100ms, it should wait till there's been no change after 100ms and then reflect the latest change"); the bar's theme and greys are chosen to read over it (words 4.5:1 where two greys can, icons 3:1), and the page's top corners square off under it. Tabs stay in the sidebar (tabs on top is on the roadmap); no Ask AI button; Drift's own loading bar.
  Why: the user wanted Dia's layout as a choice, and picked "top row" over two rounds of prototypes (a bar on the window across all pages was liked too, but not built); and, after two more rounds of prototypes and a hover that swapped in the URL, Arc's centred address that shows its URL only when clicked.
  <!-- 2026-12-06: "I want us to build this kind of layout for drift (as an option)" · "in the page, but the menu moves out into the sidebar. go another round" · "keep the "on the window" variant too. I kinda liked it too" · 2026-12-07: "top row." · of the tools beside the address: "should justify between" · "reduce the padding around the main web view. peek would need its own top bar" (with a Dia screenshot of its Peek)· of the address and its hover (a tooltip with the URL then): "this right here is genius. but we can refine it" · "riff a centred reveal.. no tooltip" · "what if the url is longer than the domain + title" · "no animation on the reveal" · "okay so keep swap" · "lets do it full width" · "left aligned" · then, with screenshots of Arc's: "lets use this pattern. no reveal till you click and it shows in the palette" · "be sure to implement the arrowed dropdown as per my screnshot" -->

- **Above the page, the sidebar's top row is ⋯ (Drift's menu) on the left and the account on the right, as Dia has its avatar (`AccountButton` in `ToolbarView`, `Account.cs`). The account is the Microsoft account the Profile you're on is signed in to, the one Drift signs you in to Microsoft sites with, so each Profile shows its own: Windows' (its picture) while automatic sign-in is on, another (a person, unnamed: Drift can't tell whose), or none (an outline). Clicking it opens Settings › Account; it has no menu of its own.** No search in the row, and the Profile row stays under the Essentials as it was (its icon, its name, ⋯ on hover, its right-click menu). In the sidebar layout there's no account button; the address takes the row.
  Why: moving back, forward and the address onto the pages left the row empty; the user picked Dia's avatar for it, as the account Drift signs you in with, per Profile.
  <!-- 2026-12-07: "we can add a user button" · "lets keep threedot menu and then use the profile image (on the right) as the profile dropdown" · "remove the search functionality" · "its the windows accoutn signed in (if any) the one we used to automatically sign you in to places" · "no it doesn't stay the same acrsoss profiles" · "remove the profiels from the accoutn dropdown" · "bring the profile ui back down to shwere it was in teh sidebar" · of its menu: "teh account button should just open settings>account" -->

- **The sidebar's own menus (⋯, +, the Profile's right-click menu) have an icon on every row, a Segoe Fluent glyph (`MenuFlyoutItem.Icon`).** A submenu's items can go without. Other menus (a tab's, a folder's) are unchanged until the user says.
  <!-- 2026-12-07: "note that we are bringing icons back to these dropdowns (as you have built them)" -->

- **Site settings is a TeachingTip (`SiteInfoTip`, `SiteInfo.cs`), as Arc for Windows' popover is drawn: WinUI's own surface, outline, shadow, tail and open and close, with white buttons on it, in the window's light or dark (not the page bar's) ("use the teachingtip", 2026-12-07; a Flyout with an arrow drawn on lost track of its button when the layout moved). Its tail points at whichever button opened it and follows it. Its content keeps 14 from the edge on every side: the tip's own 12 padding is cancelled by the content's -12 margin, since the template reads it as a StaticResource.** First view: Share and Copy link as two big white buttons, 44 tall, icon and word, as Arc's Share URL; "This site": Ad blocking, Automatic picture-in-picture (per site; only while it's on in Settings), and Zoom; then the site's row (its padlock in grey, its name, a chevron), which goes in to its details: Back, the site and "Connection is secure", Permissions (a word and a chevron each, a menu of Ask, Allow and Block), and Clear cookies and site data. No colour in any of it but the switches: no green padlock, no red Block or Clear. Zoom is Edge's menu row ("do the zoom like this"): a magnifier with a plus, then − the level + as plain buttons and full screen after them; the level resets to 100% and says Reset when hovered (as the zoom chip does, which shows a magnifier before its level).
  Why: four rounds of prototypes: Arc's popover riffed, Drill-in picked, its footer redesigned, then an action row, picked as "Zoom with the site" with the buttons made big.
  <!-- 2026-12-07: "arc on windows (insalled locally) looks so much better" · "the buttons are white the popover itself is not" · "i like drill-in but we have to redesign the footer" · "i want the actions row as before but redesign it. then we can keep teh site row (without the color anywhere)" · "remove the .connection is secure text" · "make the actions bigger" · "we need to find a way of showing the user waht this thing does (resetting zoom to 100%)" · "the plus and minus buttons should be squares always" · "give the zoom controls the same treatment as the tab group/split" · "lets use the zoom with site variant. but make sure the action buttons up top are big like i asked (as in arc's windows app)" -->

- **An Easel (`Easels.cs`, `Assets/Easel/index.html`) is Arc's, on an infinite board: a plain page (no grid, no tint; Drift's Profiles have no colour), one bar of tools centred at the bottom, styled as Figma's toolbelt, read from its own CSS ("look at their toolbar and deeply understand its css"): 48 tall, 12 from the bottom, 8 in, 13px corners, its 32px buttons 8 apart with 5px corners (concentric) and 16px icons, white (#2C2C2C in the dark) on Figma's shadow, a grey on hover with no fade, and a divider the bar's full height before the whole Easel and Search (which, while open, take Figma's grey for an open toggle, #E6E6E6 or #444, not the accent, which is only ever the tool in use); its tooltips (and every other on the Easel) are Figma's too, never the browser's: dark in both themes, 6px above the button, the shortcut after the name in a lighter white, after 300ms on a first hover, at once moving straight to the next, gone 300ms after leaving, no fade ("the hover tooltips..."), in Arc's order (select, picture, text, ellipse, rectangle, arrow, pen, then See the whole Easel, which zooms out to the whole Easel and back, and Search), the tool in use filled with the Windows accent exactly as picked in Settings (not a darker or lighter shade of it), its icon white, or black on a light accent, as Figma's toolbar does. An Easel's own address never shows: not when editing the address (Ctrl+L opens an empty bar, and what you type opens in a new tab), not in suggestions, not from Copy link. Colour and font sit in a bar over the selection, with Duplicate and Delete. Search opens where a page's find bar does, at the top right, from its button or Ctrl+F (as on a page): it finds what's written on the Easel and captures' and links' titles, sites and addresses as you type, shows "2 of 5" (or "No matches"), steps top to bottom with Enter, Shift+Enter and F3, bringing each into view at up to 100% and selecting it, at once (it's keyboard-driven, so no glide), and fades the rest while it's open; Esc closes it. The board's zoom shows where a page's does, at the end of the address or in the page's bar, while it isn't 100%, and clicking it puts the board back to 100% ("there's nowhere to see the current zoom level. put it in the page bar like on a normal page"). A new Easel is an empty board named Untitled; its name is its tab's, renamed as any tab is. Nothing on the board is a title: a big heading is just a text, there only if you write it, and deletable like anything else ("the title is not compulsory… its just a text element"). Captures are plain pictures with 10px corners and a hairline, no shadow, as on Arc's own Easels. On hover (the select tool, not while moving), a capture shows where it came from and what you can do with it, apart, as picture tools sit: at its bottom left a pill with the site's own icon (copied into the Easel's folder, never served from Drift's, which would tell any page where you've been; the site's letter till it's there) and "site / title", which opens it in Peek; in its top right corner Copy link and Open in new tab. Both keep the screen's size at any zoom, and on a capture too small on screen to hold them they sit just outside it, the source under it and the tools beside it, over its neighbours. They come in over 150ms on the strong ease-out, rising 4px. Why: "the current implementation doesn't give you any affordance except to view", two rounds of prototypes (Arc's bar from the user's screenshot, then a riff on Actions), "corner". No export and no share link.** Icons are Segoe Fluent glyphs, as in the rest of Drift, each the one Windows uses for the job (select E8B0, picture E91B, text E8D2, ellipse EA3A, rectangle E739, arrow E8AD, pen E76D, whole Easel E9A6, Windows' Fit page, search E721, Windows' Search (the whole Easel was once a magnifier, E71E, which read as search ("see the whole easel looks like 'search easel' and i kinda feel we need both")), centred in a box its own size; the Easel's own is ink on a board (EE56). A wide or off-centre glyph (E7FB) sits out of line with the rest: never use one in a row of tools.
  <!-- 2026-12-10: "the icons... they don't look right. can't we use segoe icons like the rest of the ui??" · "they are not aligned properly. look at the rectangle icon" -->
  Capture is the camera at the end of a web page's address (always there on such a page, as Arc's is) and Ctrl+Shift+2: the page dims; what's under the pointer is picked out in the accent: a picture or video (even under a see-through layer), else the smallest box that reads as one thing, a button, card, badge, swatch, link, paragraph or heading, whatever the page builds it from ("not everything is capturable… try it on my nike site"); built from elements, never an HTML string, which Google's pages refuse; click it or drag over the page (Esc stops). Beside it, a menu: "Add to Easel" over each Easel (the last used first, on Enter), New Easel, then Copy and Retake. You stay on the page; the picture flies from where it was into its Easel's row in the sidebar (400ms on the strong ease-out, shrinking to the row's icon, fading over its last 120ms; the row gives a press as it lands; with the sidebar hidden or the row out of view it doesn't fly, and with Windows' animation effects off it fades where it is), and a toast says "Added to …" with Open. The dim and its hint come in over 120ms (the hint drops 4px); the box that follows the pointer never glides, and the overlay goes at once when you pick, since a fade would be in the picture.
  Why: three rounds of prototypes: Arc's toolbar from its screenshot, "no export, please", "looks good in accent", then Capture, then "looks good. build it". The capture style was read from Arc's shared Easel the user sent (arc.net/e/…).
  <!-- 2026-12-10: "i want us to plan and build arc's easel feature for drift" · infinite whiteboard, chosen over Arc's fixed-width page · "no export, please" · "looks good in accent. prototype the capture too" · "looks good. build it in thedemo" -->

- **Every popup and flyout has rounded corners (8px). A custom `FlyoutPresenter` style must set `CornerRadius`**, since its own style drops the default. Checked by `Drift.Tests/PopupStyleTests.cs`.
  Why: a popup with sharp corners looks broken next to the rest.
  <!-- 2026-11-17: "it also opens with sharp borders" (the Change icon popover) -->

## Text

- **Drift's interface is set in Segoe UI Variable Display, falling back to Segoe UI.**
  It's set once, in `Styles/Text.xaml` (`ContentControlThemeFontFamily`, and the TextBlock style built on it); nothing names a font of its own except emoji (Segoe UI Emoji) and icons.
  <!-- 2026-11-23: "Segoe UI Variable Display - font it should use" -->

- **Three sizes for words in the sidebar and its surfaces: 14 for what you pick by name (tabs, folders, menu rows), 13 for labels over a group and lines under a title, 12 for counts, badges and timecodes. Nothing you read is smaller than 12.**
  A label heading a group (the Space's name over its tabs) is 13 SemiBold in the secondary grey: the weight, not a smaller size, sets it apart from the tabs. Its area is Zen's: 44 tall with a 16 icon, and a tab's hover fill (36 tall, radius 8) inset within it (2026-11-25, at 28 tall with a 14 icon: "the space's title area is too small ... see how zen does it"). Still under 12, to bring up when next touched: the Library's tab captions and its history and bookmark sites, the mini player's timecodes, the calendar card's hours and Join (11), and an Essential's meeting countdown (10).
  Why: at 12 regular in a light grey the Space's name was hard to read; Arc's is 12 SemiBold and darker, and Drift goes a size up.
  <!-- 2026-11-24: "the text sizing for the space label... seems small and difficult to read. if there's no guidance in design.md, lets decide on something" -->

## Color

- **Cards in the sidebar are translucent white over the window's backdrop: `DriftFolderCardBrush` (#59FFFFFF light, #0EFFFFFF dark). Never in-app acrylic in the sidebar.**
  Why: the look wanted is "kinda transparent, kinda like acrylic"; in-app acrylic can't see the window's own backdrop (`DesktopAcrylicBackdrop`), so it renders solid white.
  <!-- 2026-11-17: "noo it should be kinda transparent (kinda like acrylic)" · "make it a bit more transparent" -->

- **Text reads at 4.5:1 or better against what's under it, on a hovered row too; icons, dots and other marks at 3:1. Checked by `Drift.Tests/ContrastTests.cs`.**
  Secondary text is `DriftSecondaryTextBrush` (#666666 light, #A0A0A0 dark), never a lighter grey or text faded with Opacity. A Profile you're not on is its icon at 60% (`ProfileOrder.IconStrength`).
  Why: the old grey (#888888) was 3.4:1 on the light sidebar, and the other Spaces' icons at 45% were 2.2:1.
  <!-- 2026-11-24: "check the spacing, color contrasts" -->

## Spacing & layout

- **When a row is short of room, its text truncates first. Its buttons are never pushed out or clipped.**
  Why: a button you can't see can't be used; the name can always be read on hover.
  <!-- 2026-11-17: "the x ... can get hidden when the sidebar is not wide enough (the folder name should truncate...)" -->

- **List rows (tabs, history, downloads…): titles and subtitles run to the row's edge.** Buttons shown only on hover must not keep a column or margin while hidden: collapse them (`Visibility.Collapsed`, not `Opacity` 0), and make the text give way only while they're showing, or swap with the icon as tab rows do. Check row text in a screenshot before reporting.
  Why: early truncation was flagged twice, on sidebar tabs and on history rows (an invisible Auto column of hover buttons cut the titles short).
  <!-- 2026-11-13: "remember not to do this again" -->

- **Keep Drift dense and quiet: list rows as tall as a sidebar tab (38px), 2–3px apart; shadows faint (the selected tab's is #05000000 in light mode).**
  Why: Arc's density; heavy shadows and spacing read as clumsy.
  <!-- 2026-11-16: "reduce the command bar items's heght. it seems really spaced out" · "reduce teh tab shadows and the main web area's shadow" -->

- **When a row grows into a card, each extra line gets its own icon in the row icon's column (16px wide, at the row's left padding), its text starting where the row's title does. Never leave an empty indent under the icon.** (The meeting card: a clock, a camera, people.)
  Why (inferred, approved): an empty 36px indent reads as wasted space, and the icons let the card's lines be scanned at a glance.
  <!-- 2026-11-26: "[screenshot] this margin.. lets looks at different ways of redesigning it to remove the margin", then "icon column" -->

## Motion

- **Selection indicators switch instantly; they never slide between items.**
  Why: switching is frequent, and a slide reads as lag.
  <!-- 2026-11-16: "the active tab indicator for split tabs should not slide - just switch it immediately" -->

- **Popups open at once, even the first time.** Load their data and fonts at idle soon after start (as `WarmIconPickerSoon` does for the icon picker).
  Why: a slow first open feels broken.
  <!-- 2026-11-17: "the 'change icon' popover takes too long to load the first time (can we preload it?)" -->

- **The Library opens one thing after another: the tabs fade out (about 60ms), then the Library slides in from wholly off the window at full strength, never faded, and lands with one small bounce ("Lively": 95% there in about 140ms, about 6px past over 208px).** Shutting is a little quicker and bounces less (about 3px). That's from a button or a key; fingers that let go moving carry their own speed on a spring of their own (`LibrarySwipe.Motion`, tested by stepping the spring).
  Why: crossing its width in 90ms with a 10px wobble it seemed to appear rather than slide; fading in across the tabs looked like two things on top of each other; and the 250ms drawer that followed was too soft and didn't land.
  <!-- 2026-11-24: "the library should slide in. not just appear"; "the sidebar should be almost faded out completely before the library comes sliding in. currently it looks like its overlapping and its ugly"; 2026-11-25: "refine the animation timing"; 2026-11-27: "its quite soft and non-bouncy now. it doesn't 'hit' as naturally now. it should be a tad bit more springy and a bit faster", then "i like it lively" from four prototypes -->


## Interaction

- **Every clickable row and button in the sidebar and popups has a hover state, and it's the inactive tab's hover (`DriftHoverBrush`), never white.**
  Why: hovers should look the same everywhere, as the tabs' do.
  <!-- 2026-11-16: "the new tab button becomes white when you hover. it should be like when you hover the inactive tabs" · "i don't see any hover state when i hover on this" -->

- **A hover fill has the same size, inset and radius as the selected card it could become; never larger.**
  Why: the hover previews the selection; a bigger fill looks like a different element.
  <!-- 2026-11-17: "hovering shouldn't look like that (on the right) since its not that big" -->

- **Small chrome affordances on the page (such as the page dots) rest small but clearly visible (about 80% opacity), grow when the pointer comes within about 56px, and act when it reaches them.** Never faint, never only on hover.
  Why: they must be easy to find, and coming near is enough of an ask.
  <!-- 2026-11-17: "should only enlarge when i bring my mouse close to it" · "when i'm even closer, it should open the menu for me" · "they should be more noticeable and prominent" -->

- **Resize grips (the split divider, the sidebar's edge) are invisible until the pointer is on their hit area, where the resize cursor shows.**
  Why: a grip at rest is clutter; the cursor tells you it's there.
  <!-- 2026-11-17: "it shouldn't show until the user places their mouse over the gap to drag (when the mouse switches to the up down arrow)" -->

- **Dragging to move shows the move cursor (`SizeAll`); dragging to resize, the resize cursor.**
  Why: the cursor confirms what the drag will do.
  <!-- 2026-11-17: "when dragging, the cursor should be that plus cursor with arrowheads at each point" -->

- **A new place that offers actions on something (a hover list, a pill, a command) follows the same rules as that thing's right-click menu.** Live folders never offer New tab.
  Why: the same thing shouldn't allow different actions depending on where you click.
  <!-- 2026-11-17: "isn't it weird that its supposedly affording me the ability to add a custom tab to a live folder??" -->

- **A two-finger swipe back or forward brings in Chrome's and Edge's arrow from the side of the page; the page itself never slides with the fingers, as Safari's does, and there's no setting for it.**
  Why: the sliding page is a Mac gesture; on Windows it feels foreign.
  <!-- 2026-12-01: "remove the page slide.. its foreign on windows" -->

- **Never add buttons or menu items for features Drift doesn't have yet; put the feature in `Drift/ROADMAP.md`.**
  Why: a button that leads nowhere promises something Drift can't do.
  <!-- 2026-11-17: "you can hold off on extensions. we haven't built those yet" -->

- **In a stack of avatars or chips, each item has its own tooltip and automation name. The overflow count ("+3") has neither. Never one tooltip for the whole stack.**
  Why: "for stacked avatars like that, each avatar should have its own tooltip"; the count has nothing to name, and listing the hidden people in a tooltip would be a hidden list (inferred, approved).
  <!-- 2026-11-26: "[screenshot] the tooltip lol" · "oh add a tooltip. i'm just saying its designed wrong. for stackedavatars like that, each avatar should have its owntooltip" · "the +3 shouldn't have a tooltip" -->

- **An action lives on one surface. When a new surface takes it over, remove it from the old ones.** (Join is the meeting card's alone; the calendar's tile and pinned row only count down.)
  Why (inferred, approved): two Join buttons for one meeting compete for attention, and it isn't clear which is the real one.
  <!-- 2026-11-26: "(and i think the join button on the essential's tile has to go?)" · "yes." -->

- **A notice or toast never repeats what's already on screen; it shows only when the surface carrying that information is hidden or closed.** (The meeting reminder comes only when the meeting card can't be seen.)
  Why (inferred, approved): a toast over a card saying the same thing is noise, and teaches you to ignore toasts.
  <!-- 2026-11-26: "we also have to discuss what happens to the toast notification when there's a meeting in 5 minutes" · "yes." -->

## Copy

Drift's voice follows Arc's: see the `write-copy` skill (`.claude/skills/write-copy/SKILL.md`) for how each kind of string is worded. The rules below still apply on top.

- **Subtext only when it's needed to understand a control.** Default to the label alone; don't restate what the control already shows (no "Off for this site" under an unchecked toggle); keep status short ("Connection is secure").
  Why: redundant lines were removed from the site settings panel as noise.
  <!-- 2026-11-05: the toggle's "Blocking ads… / Off for this site" line and the encryption note removed -->

- **A line under a label is a whole thought, never a fragment leaning on the label: don't start it with a preposition or conjunction ("With", "From", "For", "And" and the like).** "With uBlock Origin Lite" becomes "Drift uses uBlock Origin Lite to block them."
  Why: a fragment reads as a broken sentence.
  <!-- 2026-11-20: "don't start sentences with 'With' like 'With uBlock blah blah'" -->

- **A row's subtext describes the setting; its value lives in the control on the right** (a folder in a picker, as Arc's Download location), never in the subtext.
  Why: every other row reads that way; a value in the subtext breaks the pattern.
  <!-- 2026-11-20: "'Save downloads to' has its value in the subtext instead of using the subtext as a description. that diverges from the rest of the ui" -->

- **Full stops: a single line of one sentence or less has none; two or more sentences end every sentence with one; an error written as a message, a confirmation body and an intro always end with one (a one-line status beside its button, such as "We couldn't reach Gmail", doesn't).** ("Your files stay where they are" · "Update in progress. Hang tight!" · "This action is permanent.")
  Why: Arc's pattern; the app had both kinds side by side under the same kind of label.
  <!-- 2026-11-20: "our use of punctuation in the app seems inconsistent. full stops especially" -->

- **Status lines speak only when something needs the person (signed out, couldn't reach it); never the same line repeated down a list.** All well, still loading, or not set up says nothing.
  Why: a status under every row is a wall of text.
  <!-- 2026-11-20: "so much text sigghhh" (the previews sheet with "Pin … to see it here" under four rows) -->

- **Write for an ordinary user, not an engineer: no lines describing internal behaviour.** If a line needs knowledge of how the browser works to make sense, drop it.
  Why: ordinary users wouldn't understand it.
  <!-- 2026-11-15: "If it recovers, it comes back by itself." cut from the page-hang card -->
