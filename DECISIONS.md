# Decisions

Newest at the bottom. Each entry says what was chosen and why.

## 1. The notification listener works without a package (tested first)
`tools/ListenerProbe` is a tiny ordinary (unpackaged) program. Result on this PC, 26 Dec 2026:

| Check | Result |
|---|---|
| Package identity | none (as expected) |
| `GetAccessStatus()` | **Allowed** |
| `GetNotificationsAsync()` | **works** (returned 25 items; only the count was printed) |
| `NotificationChanged` event | **fails**, error 0x80070490 "Element not found" |

So: no MSIX package, certificate or Developer Mode is needed. Because the "something changed" event
fails without a package, the app asks Windows for the current list every 1.5 seconds instead.

## 2. WPF for the screens
It builds and runs with only the `dotnet` command, supports transparent sliding windows, and includes a
dark Windows 11 ("Fluent") look. WinUI 3 would need extra packages and is fussier without Visual Studio.

## 3. Privacy while building
Your real notifications are readable already. During the build only counts and yes/no facts were printed,
never app names, titles or message text.

## 4. F12 uses a backup method
Windows refuses F12 as a normal global hotkey (it is reserved for debuggers). The app tries the normal way
first and, if refused, watches the keyboard for that one key only. Other keys are passed straight on and never
stored. If another program has already taken the key press (Deskflow does this while the mouse is on the Mac),
the app ignores it. Limit: the backup method can't see keys while a program running "as administrator" is in front.

## 5. Panel behaviour
- Cards stay until dismissed here, even if Windows removes them. Dismissing here doesn't touch Windows' own
  notification centre unless you tick the setting.
- Dismissed notifications are remembered by number and time only (state.json), so they don't return after a restart.
- At most 300 notifications are kept, in memory only.
- We don't know where Phone Link puts the iPhone app's name. If the first or last line is exactly a known app
  name it is used; otherwise the card is grouped under "Phone Link".

## 6. Mute and focus modes
- Mute only stops pop-ups. Notifications still collect silently in the panel, so nothing is lost.
- A focus mode only stops pop-ups; cards still arrive in the panel (changed in 58).
- Order inside a mode: blocked person, allowed person, blocked app, allowed app, then "everything else".
- Study starts with an empty list of people, so nothing pops up until you add someone. Gaming starts with no pop-ups.
- A person's name is looked for in the title and before a colon in the text. This errs towards showing
  a message rather than losing one from somebody you chose.

## 7. Rules and the hidden list
- "Mute this sender" fills in that person, everywhere. "Mute this chat" fills in that exact title, in that app.
  Both open the rule editor first, which shows what the rule would match now, so a wrong guess can be fixed.
- Rules only hide; they apply in every mode and win over a mode's "let through" lists.
- The hidden list (hidden.dat, encrypted like the history, see 56) keeps 200 entries unless changed.
- "Show details" on a card shows each line exactly as Windows gave it, to learn Phone Link's format.

## 8. Automatic checks stay out of the way
The PC was in use (a game) during the build, and the first checks briefly opened windows and pressed F12 over it.
Since then the picture test draws off-screen, and tests that press keys only run after 10 idle minutes.

## 9. Pop-ups, starting with Windows, and replies
- Pop-ups appear on the panel's monitor and side, three at most, for 6 seconds. They never take the keyboard.
- "Start with Windows" is on, as you asked. It takes effect the first time you start the app and can be unticked.
  It uses your user's own start-up list (registry, HKCU Run), which needs no admin rights.
- Reply opens the linked chat, else Instagram's inbox for Instagram, else Phone Link for anything from the phone.
  For ordinary Windows programs it only copies. Only https addresses are opened, and Instagram links must be on instagram.com.
- Copied replies are marked "don't upload to the cloud clipboard".

## 10. Styling
All colours, sizes and styles are in `src/NotifPanel/Theme.xaml`. Layout is in the other .xaml files.

## 11. No extra packages in the app
The app used only Microsoft's .NET and Windows parts until number 15 added WebView2. The tests use the standard xunit test packages.

## 12. Reading the iPhone directly over Bluetooth
On 26 Dec Phone Link received messages but sent no Windows notifications (its last Instagram one was 21 Dec), so the
listener had nothing to read. iPhones offer their notifications to paired Bluetooth devices through Apple's published
"Apple Notification Center Service". With real notifications on, the app now reads that directly (`IPhoneSource.cs`,
`Ancs.cs`) and uses the Windows listener for the PC's own apps, skipping Phone Link so nothing shows twice.
It can be switched off under Settings, General. It only reads: it never dismisses or answers anything on the phone.
The iPhone must stay paired, because the pairing made for Phone Link is what allows this.

Confirmed the same night: real Instagram messages arrive this way, and Samuel reports it still works with Phone Link
terminated. The Bluetooth pairing is still needed. Not yet checked: group chats, a long disconnection, a PC restart.

## 13. Group names come in the subtitle, if the group has a name
The iPhone sends the sender as the title and the group as the subtitle. Checked on 98 real notifications (lengths only):
39 had a subtitle, including Instagram and Messenger, and the entries matched what Phone Link lists. Samuel's test
group had no name; for those the iPhone sends no subtitle, and Phone Link shows none either. Such a message can't be
told from a direct one, so cards offer "Mute this chat" only when a chat name was supplied, and always offer
"Mute (person) everywhere" and "Mute (person) only in (app)".

## 14. Catching up after being closed
When it connects, the app switches the iPhone's notification sign-up off and on, which makes the iPhone resend what is
still in its notification centre. These fill the panel without popping up. Dismissed ones stay away.

## 15. Instagram replies go into a small window; you press Enter
Samuel dropped the original "never automate Instagram" rule for this on 26 Dec, but chose to leave auto-enter out.
Send opens the chat in a small window (`ChatWindow`) on a monitor other than the game's, puts the reply in and stops.
The app never sends. After you press Enter the window hides, closes 8 seconds later and hands the keyboard back.
- It uses Microsoft's WebView2 (the Edge engine already in Windows 11), the app's only added package.
- No key presses are faked in the game or on the PC for this: the text goes straight into the page. If the page refuses
  it, the reply is copied instead. If the window is closed unsent, the reply goes back on its card.
- Notifications don't say which chat they're from, so each chat is picked once and remembered. A named group is
  remembered separately from the sender's private chat. An unnamed group can't be told apart, so check the chat first.
- The Instagram login and the browser's own cache are kept in `%APPDATA%\NotifPanel\instagram`. "Log out of the
  Instagram window" under Settings, Linked chats, deletes them.
- Opening a chat may mark it as seen. Instagram may restrict accounts that it thinks are automated.
- The tests use a made-up page and never contact Instagram, so a change to Instagram's site can break this unnoticed.

## 16. Getting the keyboard when a game is in front
The panel now claims a hotkey no keyboard has, presses it itself, and comes forward when Windows reports it. Windows
allows that for hotkeys. Not yet tried with a game in front.

## 17. Order and folding
The button beside the focus mode switches between "Grouped by app" (default) and "Newest first", one list across all apps.
Clicking an app's heading folds its cards away. New cards don't unfold it, but the count goes up. Both are remembered.

## 18. People with the same name
The iPhone sends only a display name, with no id. So an Instagram name can have several remembered chats, and the reply
window checks each one for the message being answered before putting the reply in. This also helps with unnamed groups.
If it can't find the message (a photo, a very old one, or a message under 6 characters when several chats share the
name), it puts nothing in until you confirm the chat with the button. With only one chat remembered, a short message
such as "ok" could match by chance, so still look at the chat before pressing Enter.

## 19. Replying from a pop-up
Pop-ups have a Reply button that works like the one in the panel. They still never take the keyboard by themselves, only
after you click Reply, and they stay up while you type. Opening the panel moves a half-typed reply there.

## Confirmed by Samuel on 26 Dec
A reply on the real Instagram site: the message was found in the right chat, the text went in, Enter sent it and the
window closed. F12 then Esc works over a borderless game. In exclusive full screen F12 takes you out of the game and Esc
returns to it; opening without the keyboard on the other monitor was offered for that, not built.

## 20. Icons, layouts, colour emoji
- Icons for 44 common apps are built in (`src/NotifPanel/Icons`), downloaded once from Apple's public App Store list while
  building. The app never looks icons up, so nobody learns which apps are used. PC programs use the icon Windows
  supplies; anything else gets a coloured letter. To add one, put a 128x128 `name.png` in that folder and rebuild.
- Three layouts (standard, big icon, compact), chosen separately for pop-ups and the panel under Settings, General, Look.
- WPF draws emoji in black and white, so cards use the Emoji.Wpf package. The reply box you type in is still black and white.

## 21. Command box and timed mutes
"Mute Samuel for 15 minutes" is understood by simple rules on this PC (`Commands.cs`), not by an AI service: that would
send what you type over the internet and need a paid key. A timed mute stops pop-ups only; the cards still reach the panel.
It goes by name, so two people with the same name are both muted. It is also on each card's ⋯ menu.

## 22. Exclusive full screen: left as it is
Samuel plays in borderless, so nothing was added for exclusive full screen.

## 23. Gaming mode by itself
Every 3 seconds the app checks whether the window in front fills a monitor and belongs to a game: installed in a known
games folder, or on the list of games Windows keeps for the Game Bar. It only asks Windows for the program's name. Gaming
mode stays on until that program closes, then the earlier mode returns. Picking a mode yourself always wins. Games in a
normal window aren't noticed.

## 24. VIPs, snooze, history
- VIPs get through every focus mode, Gaming included, and "mute everything". A rule or timed mute for that person still wins.
- A snoozed card comes back at the top and pops up if pop-ups are allowed then. Its key and time are saved, not its text,
  so after a restart it can only come back if the iPhone or Windows still has the notification.
- History (up to 1000) is in memory only, because of the rule about not saving notification text. Saving it to disk
  would need Samuel's OK.

## 25. The app took the keyboard when starting (fixed)
WPF makes an invisible window at start-up, and Windows sometimes gives it the keyboard about 16 ms later, so typing went
nowhere until you clicked something. For its first two seconds the app now watches for this and gives the keyboard
straight back (`Native.GiveKeyboardBackAsync`). Checked over 16 starts: it happened in 13 and was put right each time.

## 26. Type straight away
- Opening the panel puts the keyboard in the command box. Typing after clicking a button goes there too.
- Every card and pop-up has a full-width reply box instead of a Reply button. Clicking anywhere on a pop-up starts a reply;
  it used to open the panel, which is now only F12 or the tray icon. In the compact layout the arrow opens the box.
- Clicking away without typing anything cancels.

## 27. History saved after a restart
Samuel asked for this on 26 Dec, which changes the earlier "memory only" rule (24). The newest 1000 are in `history.dat`,
encrypted with Windows' own per-account encryption. It can hold private messages and codes. Settings, History has a switch
that also deletes the file. Clearing history stays cleared. Demo notifications are never saved.

## 28. Urgent
- `Urgency.cs` guesses with English word patterns on this PC: a time or day plus a plan or question, or a pressing phrase.
  Adverts and calm phrases ("no rush") are left out. Urgent cards are listed first in both orders and not repeated below.
- Only the words in Settings, Alerts (urgent, asap, emergency) also get through mutes, quiet hours and focus modes. A guess
  never does, so a wrong one can't interrupt. Rules and a person's own timed mute still win.
- "Not urgent" on a card moves it back. Only its key is saved.

## 29. Quiet hours and Do not disturb
- Quiet hours stop pop-ups between two times every day. They don't switch focus mode, which would clash with automatic Gaming mode.
- Do not disturb is a fixed mode that stops every pop-up, VIPs and urgent words included, until switched off. A game
  doesn't replace it.
- The bell is only crossed out while pop-ups are off.

## 30. Reply arrow
On by default: cards show a small arrow, and the reply box opens when it is pressed. Settings, General, Look brings the
always-visible box back. Clicking a pop-up still starts a reply.

## 31. No invisible leftovers
If the app fails while starting it now closes. Before, it stayed running unseen and would have blocked the next start.

## 32. iMessage and text replies through the iPhone
Samuel asked on 26 Dec for one-to-one replies to go straight from NotifPanel, without Phone Link or pasting. So here,
unlike Instagram, Enter or Send really sends. It uses the Bluetooth services made for cars: messages (MAP, to find the
sender's number and send) and contacts (PBAP, only if the inbox doesn't settle it). Both are held in memory only.
- It never guesses: same name and same message text first, then a name with exactly one number. Otherwise it doesn't send.
- It never sends twice by itself. If the connection drops while sending, it says the reply may have gone.
- Groups are refused when the iPhone gives a second line (the group's name or members). Whether an unnamed iMessage
  group always has one hasn't been checked.
- Only one program can use the connection. When Phone Link ran in the background the test was refused; after closing it, it worked.
- Paired without Phone Link (tried 26 Dec), the link for messages is closed until it is used, so NotifPanel now opens it itself. The iPhone answered "forbidden" (C3)
  while its Show Notifications switch was missing. After being asked, the iPhone showed the switch, and with it on it answered yes. Phone Link was also running
  in the background, so it isn't certain which of the two brought the switch. The guide now has a step that asks.
- Tested on the real iPhone up to finding the number (10 of 10 right, all from one sender). Samuel then sent a real reply from the panel, after pairing without Phone Link: it works.

## 33. iPhone battery
The panel shows the iPhone's battery next to the mode buttons, read over the same Bluetooth connection as notifications
and updated when the iPhone reports a change. It is hidden while the iPhone isn't connected, and yellow at 20% or less.
- AirPods: they announce their battery to nearby devices when their case is open. On 26 Dec one AirPods-type signal was
  picked up, but in a form without readable levels. Needs a test with the case open next to the PC.
- Apple Watch: not paired with the PC, and no battery level was found in what nearby devices announce.

## 34. Widgets
Small extras at the top of the panel, above the messages. They only update while the panel is open.
- **Music** uses what players share with Windows, and the iPhone's own music service over Bluetooth. A paused player stays for ten minutes.
  The iPhone answered, but no song name has been seen from it yet.
- **Timer** is typed in the command box and survives a restart. When it ends it pops up and makes a sound even in Do not disturb,
  because the user asked for it.
- **Weather** is off until switched on (Samuel's choice, 26 Dec), as the app otherwise stays offline. It sends the typed town, or its position
  rounded to about a kilometre, to Open-Meteo: free for non-commercial use, no account, credit with a link required. They
  keep server logs, which can include positions, for 90 days. If this app is ever sold or has adverts, a paid plan is needed.

Compact cards and pop-ups now show the time as well.

## 35. Google Calendar, one entry per song, clearer battery
- **Google Calendar** is off until switched on and goes online only to Google. It uses the calendar's own "secret address", so there is no
  sign-in and it can only read. That address works like a password: it is saved encrypted (`calendars.dat`) and only accepted if it is
  really on calendar.google.com. Events stay in memory. It asks again at most every 15 minutes, while the panel is open.
  The free Ical.Net library (MIT) works out repeating events and time zones.
- **Music:** Spotify on the iPhone also shows what the PC plays, so the same song on both is shown once, on whichever is playing.
- **iPhone battery** is now a drawn battery under the title, green, and red at 20% or less.

## 36. Opening beside the Start menu
- Pressing the Windows key also opens the panel (Settings, General, Panel; on by default). It leaves the keyboard with Start, so typing
  to search still works, and closes with Start unless it was clicked.
- Start's size differs between PCs, so it is measured every time, from the places of the parts inside it (never their names or contents).
  The panel sits right beside it, as tall as Start, on its usual side if there is room, or else the side with more.
  It opens at once where Start was last time (kept per monitor in the settings), then moves if Start has changed. If neither fits, Start covers part of the panel,
  because Windows always keeps Start in front. It opens on the monitor Start is on.
- The app watches Windows' own "shown" and "hidden" events for Start. It doesn't read or press keys for this.
- Not done: a real slot in Start, like Phone Link's. It only allows simple cards, needs a different kind of install, and would keep
  message text in an unencrypted file. The app can't remove Phone Link's panel; the phone button beside Start's search box hides it.

## 37. Themes
- A theme is colours, fonts, corners and a shape (`Theme.cs`); each shape's layout is one file in `src/NotifPanel/Shapes`. They switch while
  the app runs. "Default" is compared with pictures from before, and unit tests check that the built-in text colours are easy to read.
- The closed panel waits far off-screen, already drawn, so opening only has to move it. That is why it keeps up better with Start.

## 38. Pop-up styles
- Banners (as before), Kill feed, Taskbar ticker, Edge glow, Drop pill and People dock, under Settings, Look. Gaming mode can have its own.
- With the kill feed, the panel's key opens the newest message ready to reply; pressing it twice quickly mutes for 15 minutes.

## 39. Theme studio
- Starts from any theme and never changes the built-in ones. The preview is the real panel with made-up messages, so it can't differ from the result.
- Hard-to-read colours give a warning but can still be saved. Icons are copied, shrunk, into the app's data folder. Layout can't be dragged around.

## 40. The clock and Windows+N
- Windows has no setting for this. A see-through button lies over each monitor's clock, and hides when a window covers the taskbar.
  It finds the clock by its place in the taskbar. If a Windows update changes that, the clock simply works as it always did.
- Windows' notification centre stays on, because NotifPanel reads the PC's own notifications from it. Shift+click or right-click the clock, or use the tray menu, for Windows' own.
- For Windows+N the app watches the keyboard, as it already did for F12, and reacts only to those keys. Nothing is recorded.

## 41. One file to hand out
- `sh make-app.sh` makes `share/NotifPanel.exe` (about 79 MB), with everything inside. A version that starts "prepared" was 98 MB and no faster, so it was dropped.
- It isn't signed, because that costs money, so Windows may warn people the first time. New people get a short guide to pairing their iPhone.
- Pairing through Windows' own Bluetooth settings, without Phone Link, works (tried 26 Dec). The guide still has a fallback.

## 42. Refresh, and catching up
- The iPhone only sends older notifications again after a fresh sign-up. While Phone Link is open that doesn't happen: after switching the sign-up off,
  it still reads as on. So Refresh reconnects, and if nothing is resent it offers to close Phone Link. It is never closed without a click.
- After a restart or Refresh, the last day's iPhone notifications come back from the saved history, unless they were dismissed here.

## 43. Pinned
- The pin on a card keeps it in a "Pinned" group at the top, through Clear all and restarts. Dismissing or unpinning ends it. Focus modes and rules still
  hide pinned cards. After a restart the text comes from the saved history, so with history switched off pins don't survive one.

## 44. Your own pictures
- The studio can put a picture behind the panel, as well as replace app icons. Pictures are copied, shrunk, into the app's data folder.
  How strongly it shows can be changed, so text stays readable.

## 45. Clipboard history and the icon
- Off at first (Settings, Widgets), because people copy passwords. It keeps five texts in memory only, and skips what password managers mark as private.
- The app's icon is `src/NotifPanel/app.ico`: a bell with a dot, drawn for this app, in six sizes.

## 46. Ready when it opens, and search in the panel
- Widgets are kept up to date while the panel is closed, so they no longer appear halfway through opening. Weather is therefore asked for every 30 minutes and
  the calendar every 15 whenever they are switched on, not only while the panel is open. Moving the panel as one picture was tried and was no smoother.
- The search button looks through the history inside the panel. Esc or Back returns to the cards. Clearing and switching off history stay in Settings.

## 48. Start and the panel, centred together
- While Start is closed, its window is moved sideways by half the panel's width, so it opens there and nothing jumps. Search moves with it while the panel is open,
  and back to the middle afterwards. Only their place changes, nothing is saved in Windows, and closing NotifPanel puts both back.
- Not done if the taskbar's icons are on the left or there isn't room. If Windows moves Start back three times in a row, the app stops trying until it restarts.
- Settings, General, "Working with Windows" has switches for this, for opening with Start, and for replacing Windows' notifications. All are on at first.

## 49. Settings laid out like Windows' own
- Pages are listed on the left, each with a heading. Every setting is a row: name and one short line on the left, its switch, list or button on the right.
  The whole row of a switch can be clicked. Pop-ups have their own page, apart from Look. Styles are in Theme.xaml (SettingRow, SettingBlock, SwitchRow).
- Clicking the clock while the panel is open closes it. Before, "Close when I click somewhere else" closed it first and the click opened it again.
- The panel fades out in step with Start, and is gone at the latest when Windows hides Start. Pressing the Windows key again quickly brings it back too.

## 50. Click to open, muting an app, custom times
- Clicking a card opens its program if this PC has it: by Windows' own id for PC notifications, by name for iPhone ones (not Apple's own apps, whose names
  Windows also uses). Otherwise the click starts a reply. The card stays, unlike in Windows.
- The ⋯ menu can mute a whole app for 15 minutes to 3 hours, or a custom time. "Custom…" now asks at the top of the panel instead of in a window, and understands
  "45", "2 hours" or "1h 30m", up to 7 days. The longest times are for all mutes.
- The clock button used to vanish for a moment when its own explanation lay over it, when Windows didn't answer, or when the taskbar was lifted above it.
  Then the click reached Windows' clock. It now ignores the first two and reacts at once to the third.
- MIT licence, copyright Samuel Mock (LICENSE).
- No month calendar for now: Samuel wondered whether Google Calendar covers it.

## 51. Clicking a message opens its chat, if the chat is linked
- A notification names the app, the sender and the text, but not where the chat is. So without a link only the app can be opened.
- With "Link this chat" the click opens that chat. Discord links open in the Discord program (`discord://`), and one link counts for everyone in a channel.

## 52. PC health widget
- Processor, graphics card, memory and disk, from the same Windows sources as Task Manager. On by default, off under Settings, Widgets.
- The graphics card's temperature comes from Windows and was compared with NVIDIA's own tool. The processor's isn't shown: it needs a driver and admin rights.

## 53. One message on two devices
- Apps on both the PC and the iPhone sent everything twice. The second copy is dropped if app, text and roughly the time (3 minutes) match, and for short texts
  also the name, or within 15 seconds. The kept card learns which PC app to open. Each message has at most one copy, so "ok" twice stays twice.
- Copies with different words are not joined, because hiding a real message is worse than showing one twice. The Claude app does this: its PC text is short and general.

## 54. The Look page is now called Theme
- A list of themes, and one picture of the panel at its real size. Choosing a theme only shows it; "Use this theme" (or a double click) switches to it.

## 55. Less memory
- Each card is made of dozens of parts, and all of them (up to 300) were drawn even though a few fit on the screen. Now the first 30 are drawn, and 10 more each time you scroll towards the end. A card being answered always stays. With 178 made-up cards, the memory in constant use went from 86 to 57 MB.
- Memory is given back to Windows about 10 seconds after the panel or Settings closes, at most once a minute, and only while nothing is showing. It takes about a tenth of a second.
- Tried and not used: .NET's own memory-saving settings. One changed nothing, the other used more.
- What's left is mostly fixed: about 47 MB arrives with the first cards, probably the colour emoji font (not proven).

## 56. The hidden list is encrypted too (version 1.0.1)
- Version 1.0 kept the text of hidden notifications readable in `hidden.json`. It is now in `hidden.dat`, encrypted for the Windows account like the history.
- At the first start the old list is saved encrypted, and only then is the readable copy deleted. If the old file is in use, it tries again at the next start.
- This doesn't protect against a program running in the same Windows account. Nothing the app can do on its own would.

## 57. NotifPanel as an ordinary window (version 1.1.0)
- Samuel asked for a standalone app like Phone Link that shows the panel. It is a second window of the same app, not a second program: two programs
  would compete for the Bluetooth connection to the iPhone. It uses the panel's own contents, so both always look the same, in every theme.
- Starting the app by hand or from the taskbar opens the window (Settings, General can change that). The key, the clock and Start still open the side panel.
- Closing the window keeps the app running by the clock. No pop-ups while the window is the one being used. Searching in one doesn't change the other.
- Only the window or panel in use may take the keyboard for a reply. The hidden panel could otherwise have taken it.
- Also fixed: changing the panel's key or the clock setting stopped "Copied" and PC health until a restart. Start is now also put back in the middle on exit.

## 58. Focus modes only stop pop-ups (version 1.1.1)
- Before, a mode also hid cards, and Study starts with nobody allowed, so the panel looked empty. Samuel wants to still see everything.
- The lists in a mode now only choose who may pop up. Only rules hide cards. Saved modes keep working without changes.

## 59. Reconnecting to the iPhone (version 1.1.2)
- After Samuel came home the iPhone often didn't reconnect. Measured: one try takes about 8 seconds, pairings were tried one after the other (there are two
  iPhones paired on this PC and one never answers), then came 10 seconds of rest. The right iPhone was only looked for about 8 of every 26 seconds.
- Now all paired devices are tried at the same time, and Windows is asked to connect by itself as soon as it hears a phone, for as long as it is away.
- Every step of connecting has a time limit, because a Bluetooth call that never answers would have ended reconnecting until a restart.
- Paired things that aren't phones are left alone once they answered, so a mouse isn't kept awake.

## 60. Folding Instagram group chats (version 1.2.0)
- Samuel asked for it, with a switch: Settings, General, "Fold Instagram group chats", on by default. Each named group with two or more messages gets a heading
  among the cards; clicking it hides or shows them. Folded, it shows the newest message. Which chats are folded is remembered (their names are in settings.json).
- Chats start open, so nothing disappears by itself. A folded chat stays folded when messages arrive; replying to one of its pop-ups opens it.
- In "Newest first" a chat's messages stand together where its newest one is. While a reply is being typed nothing moves.
- Groups without a name can't be recognised (13). Urgent and pinned messages stay in their own sections at the top.

## 61. Four picture themes, the shared parts
- Midnight Clocktower, Lotus Court, Wisteria Rain and Sakura Duel. Step 0 of the handover: colours, fonts, and `HeroView`, which draws the picture and the buttons on it.
- Samuel wants the themes to work for everybody who gets the app, without sending files along. So the pictures are built into the exe, and all four can be chosen
  already, though each one's own drawing (lamps, stem, raindrops, ribbons) comes later. This replaces the handover's "no theme visible yet" and "leave the pictures out unless asked".
- The pictures are not in git (`.gitignore`), so they can't reach the public repository by accident. Their licences aren't confirmed. `make-app.sh` says whether
  they are in, and `--without-pictures` makes an app without them; it then has the six other themes, and so does a build from the public code.
- The full picture shows from a panel height of 980 and the short one from 680, instead of 900 and 620, so that at least three messages fit with weather and music.
- Shippori Mincho B1 is 14.5 MB. Google Fonts' own small version with only Latin letters is 85 KB; its licence (OFL, no reserved name) allows that. Other letters use Windows' font.
- Sample names everywhere in the app: Karl Ye, Eli, Anish, "Weekend plans with Negative Dogs". Unit tests may keep other names.

## 62. Four picture themes, drawn as on the boards
- Samuel asked for all four at once. `HeroDrawings.cs` has the drawn parts, `Shapes/*.xaml` each theme's cards, `ThemeBox` the new card shapes, `SlipView` Sakura's paper slips.
- `ThemeBox.Lit` tells everything in a card that the mouse is on it, or that the Tab key is in it. So hidden buttons can still be reached with the keyboard.
- Panels between 700 and 980 high get the lily pads, flowers, blossoms and lamps too, in a row on the smaller picture. Sakura's fan needs the tall one; below that its modes are plain buttons.
- Different from the boards: weather and music stay below each other and above the messages, because there can be five widgets; app icons are the real ones; app colours on the slips come from the list the pop-ups use.
- Wisteria's petals push the cards below down after 250 ms, as in the handover.
- In a window wider than the picture can grow, the picture fades out at its sides.

## 63. Button highlights
- Windows gives the keyboard to a clicked button and leaves it there, so the highlight stayed after a click. `KeyFocus` shows it only for the Tab key, and any click in the window ends it. Styles use `KeyFocus.Shown` and `KeyFocus.Within`, not `IsKeyboardFocused`.
- The highlight has the theme's shape: a ring round lily pads, flowers, blossoms, lamps and the clock. Other buttons take their corners from `ButtonCorner`, Windows' own ones from `ControlCornerRadius`.

## 64. The four pictures are public (version 1.3.0)
- On 27 Dec 2026 Samuel confirmed that the four pictures may be shared, so they are in git, in the public code and in the released app. This replaces what 61 says about leaving them out.
- README and credits say that the MIT licence doesn't cover them. `--without-pictures` still makes an app without them.

## 65. Saying what is wrong with the iPhone (version 1.3.1)
- A friend's iPhone was connected, but the panel said it couldn't be found. That one message stood for every problem.
- Now it tells apart: no Bluetooth, Bluetooth off, no phone paired, paired for sound only, connected but not sharing, and out of reach. Windows lists an iPhone twice: ordinary Bluetooth for sound, and Bluetooth LE, which carries the notifications.
- The setup guide shows the same text while it looks for the iPhone.
- The same friend's iPhone worked with 1.0. The new way of connecting (59) had weak spots that 1.0 didn't: it let go of the phone after finding it and connected a second time, gave up a step after 20 seconds even on a busy PC, and asked a device of unclear type only once a minute. Now the first connection is kept, a step gets 60 seconds, and phones are asked before other devices. Whether this was the cause isn't proven.

## 66. A failed connection step is tried again (version 1.3.2)
- Samuel's own setup guide showed "Bluetooth problem (error 0x80004005)". Windows gives that general error when a step fails, for example because the phone drops out halfway. One failed step threw the found phone away.
- Now a step that fails is tried up to three times while the connection is held, and the message names the step. The error itself didn't come back in testing, so the cause is a guess.

## 67. NotifPanel pairs the iPhone itself (version 1.4.0)
- Windows' own settings paired a friend's iPhone for sound only, every time. Without a Bluetooth LE pairing the iPhone doesn't show "Share System Notifications". Samuel doesn't want people to need Phone Link.
- "Finish pairing" in the setup guide listens for Apple devices close by, reads their name and model, and pairs the iPhone that is already paired for sound, or else the closest iPhone. The user compares a code on both screens. Nothing is paired without pressing the button and accepting on the iPhone.
- Only runs on that button. It asks nearby Apple devices for their name and model, saves nothing and sends nothing on.
- Seen in testing: asking Windows for a paired device's kind (`ClassOfDevice`) throws now and then. 1.3.1 did that to choose its message, so this may be where the error in 66 came from. The kind now comes from the list of paired devices.
- Finding the iPhone was tested on Samuel's PC. The pairing itself wasn't, because that iPhone is paired already; the friend's PC is the first real try.
