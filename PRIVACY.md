# Privacy

Glass-Rea has no accounts, no telemetry, no analytics and no ads. What it records stays on your PC.

## You choose what it does

The service runs with system rights, and uses them only for what's turned on in the app's permission screen or in Settings > General > Permissions: counting each app's use, blocking apps, reading Windows' own past usage, and finding devices on your network. On a new install all four are off until you turn them on. Turning one off stops it at once. **Delete history** in the same place removes the usage, connections, devices and alerts recorded so far. The list of apps it has seen (names and program paths) stays, so blocks keep working.

## What it records, and where

How much each app sends and receives and on which network (by the name Windows gives it), the addresses and names of the computers they talk to, the devices on your network (their names, addresses, network card makers and what they say about themselves), and the alerts it raised. All of it is kept in `C:\ProgramData\Glass-Rea\data.db` on your PC and is never sent anywhere. The app's own settings (its look and window) are kept in your Windows profile. Uninstalling asks whether to keep or delete your history. The Microsoft Store version can't ask, so its history stays when it's removed: delete `C:\ProgramData\Glass-Rea` as an administrator to remove it. Its settings and logs in your profile go with the app.

**Logs.** To help fix problems, the app and the service keep plain-text logs of crashes, errors, moments the window stopped responding and anything that was slow: `%LocalAppData%\Glass-Rea\Logs` (the app) and `C:\ProgramData\Glass-Rea\Logs` (the service). They name the apps and pages involved and the error messages, and the app copies in the crash reports Windows itself keeps for Glass-Rea. They stay on your PC, keep only the last few megabytes, and are never sent anywhere: Settings > About > Logs can pack them into a .zip that you can save or attach to an email yourself.

## When it uses the internet on its own

**Checking for updates.** The app asks GitHub (`github.com`, and `api.github.com` when a release has no description file) for Glass-Rea's latest release once a day, and when you click Check in Settings > About. When a new version is out and you choose to install it, the setup is downloaded from GitHub. These requests carry only what any web request does: your IP address, and the app's name and version ("Glass-Rea/1.2.0"). Turn off **Check for updates automatically** in Settings > About and the app contacts GitHub only when you click Check. GitHub's privacy statement: https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement

**Looking for questions.** Now and then Glass-Rea has a few questions to help decide what to build next. Once a day the app asks Glass-Rea's survey service on Cloudflare (`glass-rea.temrevil.workers.dev`) whether there are new ones. The request carries only what any web request does: your IP address, and the app's name and version. The questions arrive as plain text; nothing is sent back unless you answer them (below). A new set is offered once as a Windows notification, then in a bar in the window, a week apart and three times at most. Turn off **Questions to improve Glass-Rea** in Settings > Notifications and the app stops asking. It starts off if you told the survey you'd rather not be asked.

Those are the only things the app or the service sends over the internet by itself.

## When you answer the survey

**Send feedback** in Settings > About, and a bar that asks a few times from the fifth day you use the app, open a short survey: would you like Glass-Rea in another language (and which), would you like it to ask for your feedback or tell you what's new now and then, and anything you'd like to see or change. Your answer to the second question is also kept in the app's settings on your PC. Nothing is sent until you click Send, and nothing is sent again later.

What's sent: your answers, the app's version (such as 1.2.13), and whether it's the Microsoft Store or the setup version. Nothing else about you or your PC. It goes to Glass-Rea's own survey service on Cloudflare (`glass-rea.temrevil.workers.dev`), which keeps the answers in a Cloudflare D1 database and reads them only to decide what to build next. Please don't write names, emails or other personal details in your notes.

To keep one person from sending hundreds of answers, the service counts answers per sender for the day: it keeps a one-way code made from your internet address, a secret and the date, which can't be turned back into the address, and deletes it the next day. Your address itself isn't stored. Cloudflare handles the request as described in its privacy policy: https://www.cloudflare.com/privacypolicy/

**Questions** offered by the app (above) work the same way: nothing is sent until you click Send, and what's sent is your answers, the app's version, whether it's the Microsoft Store or the setup version, and the language the questions were shown in, to the same survey service, counted against the same daily limit.

Answers carry no name, so they can't be looked up by person. To have one removed, open an issue quoting what you wrote and the day you sent it.

## On your own network

While Device discovery is on, the service names the devices on your network by talking to them directly: it pings them, asks them for their names, and listens for the announcements they broadcast. None of this leaves your network, and turning it off stops it and removes its firewall rule. [SECURITY.md](SECURITY.md#local-network-discovery) lists exactly what it sends and listens for.

## Setup

If .NET 10 isn't on your PC, setup downloads it from Microsoft (`aka.ms`, then Microsoft's download servers). Microsoft's privacy statement: https://privacy.microsoft.com/privacystatement. When setup finishes it can open temrevil.com, Tem Revil's website, if you leave that box ticked; the link goes through temrevil.com's own short link, which counts that the visit came from setup.

## Questions

Open an issue at https://github.com/TemRevil/Glass-Rea/issues.
