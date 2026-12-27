# NotifPanel

Fully vibecoded app meant to replace Phone Link with more functionality! Pls lmk if there is any bugs you encounter or features you want added.

Your iPhone's notifications on your Windows PC, in a panel that opens with the clock, the Start menu or a key.
They come straight from the iPhone over Bluetooth. You don't need an app on the phone, an account or a cable.

> **This is an early version.** Pairing has only been tested with one PC and one iPhone so far. If something doesn't work for you,
> please open an issue on this page and say which step you were on, and your Windows and iPhone versions.

![The panel with weather, calendar, music, PC health and messages, open beside the Start menu](docs/panel.png)

*The panel opens beside the Start menu. The Start menu here is a drawing, and all messages are made up.*

## What it does

- **Shows iPhone and PC notifications together**, grouped by app or newest first. Instagram group chats fold under one heading. Click a notification to open its app, if your PC has it.
- **Panel or window.** Open it beside the Start menu, or as an ordinary window you can move, resize and pin to the taskbar.
- **Replies.** Answer iMessages and texts from the panel. For Instagram, it opens the chat with your reply filled in, and you press Enter.
- **Mutes** everything, one person or one app, for as long as you like. Focus modes and quiet hours stop pop-ups, and rules hide what you never want to see.
- **Lets the important things through**: people you mark as VIPs, and words such as "urgent".
- **Takes over from Windows' notifications**, if you want: click the clock or press Windows+N. Shift+click the clock for Windows' own.
- **Keeps a searchable history**, and lets you pin or snooze a message.
- **Shows a message once**, even if the same app sends it to both your PC and your iPhone.
- **Small extras**: music controls, a timer, iPhone battery, PC health (processor, graphics card, memory and disk), and, if you turn them on, clipboard history, weather and Google Calendar.
- **Ten themes**, four of them drawn around an anime picture, and a studio for making your own. Pop-ups come in six styles, including ones made for games.

![Six themes: Default, Rail, Islands, Bubbles, HUD and Binder](docs/themes.png)

![The four picture themes: Midnight Clocktower, Lotus Court, Wisteria Rain and Sakura Duel](docs/picture-themes.png)

![Four of the pop-up styles: banners, kill feed, drop pill and chat dock](docs/pop-ups.png)

## What you need

- Windows 11, 64-bit, with Bluetooth
- An iPhone

Android phones aren't supported.

## Install

1. Download `NotifPanel.exe` from this project's **Releases** page. It is one file, with nothing to install.
2. Open it. Windows may say **"Windows protected your PC"**, because the app isn't signed (that costs money).
   If you downloaded it from this page, click **More info**, then **Run anyway**.
3. Follow the guide that opens. In short:
   - Pair the iPhone with the PC in both Bluetooth settings.
   - On the iPhone, open **Settings, Bluetooth**, tap the **i** beside the PC's name and turn on **Share System Notifications**.
   - Press **Connect my iPhone**.
   - To reply to texts and iMessages, press **Ask my iPhone**, then turn on **Show Notifications** in that same place on the iPhone.

![The setup guide: pair, share notifications, connect](docs/setup.png)

To remove it, turn off **Start with Windows** in its settings, exit it from the icon near the clock, and delete the file.
Its settings and history are in `%APPDATA%\NotifPanel`. Delete that folder too if you don't want to keep them.

## Privacy

NotifPanel has no server, no account and no tracking. Your notifications are never uploaded.

**It only goes online for things you turn on or open yourself:**
- Weather sends your town's position to [Open-Meteo](https://open-meteo.com).
- Google Calendar reads the private calendar link you paste in.
- The Instagram reply window opens instagram.com. Your login stays on your PC.

**What it saves on your PC:**
- The last 1,000 notifications, encrypted for your Windows account. You can turn this off, which deletes them.
- The notifications your rules hid. Also encrypted. You can clear this list, limit its length or stop saving it.

## If something doesn't work

- **No iPhone notifications?** Keep the iPhone close and unlocked, and check **Share System Notifications** (step 3 above).
- **iPhone connected, but the panel can't reach it?** It may be paired for sound only. Open the setup guide (Settings, General)
  and press **Finish pairing**. It makes the connection that carries notifications.
- **Older ones missing?** Microsoft's Phone Link can get in the way. Close it, then press Refresh in the panel.
- **Everything twice?** Phone Link shows its own pop-ups too. You can turn those off in Windows' notification settings.
- **Nothing over a game?** Pop-ups can show over borderless games, but not over exclusive full screen.
- **Group chats:** if a group has no name, the iPhone doesn't say that it is a group.

## Not there yet

- **Processor (CPU) temperature.** The PC health strip shows the graphics card's temperature, but not the processor's. Windows only gives
  that to programs with a special driver and administrator rights, which NotifPanel avoids. If enough people want it, it will be added
  as an option. Open an issue on this page to ask for it.

## Build it yourself

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```
dotnet test tests/NotifPanel.Tests
dotnet run --project src/NotifPanel
```

`build.cmd` puts the app in `dist`. `sh make-app.sh` (in Git Bash) makes the single file in `share`.
The reasons behind the design are in [DECISIONS.md](DECISIONS.md).

## Licence

[MIT](LICENSE), copyright 2026 Samuel Mock. The fonts and libraries have their own licences, listed in the app under **Settings, General, Credits and licences**. The pictures in `src/NotifPanel/Art` are not covered by the MIT licence; their rights stay with the artists.

NotifPanel isn't made or approved by Apple, Microsoft, Meta, Google, Discord or any other company whose app it shows. App names and icons belong to their owners.
