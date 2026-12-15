# Jelly Recs — research & route options

Goal: let ~20 users on one Jellyfin server recommend content to each other, working on **all** Jellyfin clients, without changes to Jellyfin server or any app.

Verified against Jellyfin server source at `v10.11.11` (latest stable, Dec 2026).

## The hard constraint

A server plugin (C#/.NET) can add REST endpoints, background tasks, event listeners, and admin dashboard pages. **It cannot add buttons, screens or notifications to client apps.** Clients only render things they already understand: libraries, collections, playlists, favorites, played status.

So the problem splits into three parts. Native support differs for each:

| Part | Natively on every client? |
|---|---|
| **Receive** (see recs) | **Yes**, through playlists or collections |
| **Send** (choose an item, a recipient and a note) | **No.** Only workarounds (see below) |
| **Notify** | **No.** Only outside the apps (Discord, ntfy, email) or a pop-up to clients that are open at that moment |

Anyone claiming a native "Recommend to…" button on every Jellyfin app without forking the apps is wrong.

## Building blocks (verified)

**Playlists** (`PlaylistManager`, `Playlist.IsVisible`)
- Since 10.9 they have an owner, a `Shares` list (per user, with a `CanEdit` flag) and `OpenAccess`. A plugin can create a playlist owned by Alice and shared only with Bob, and only Bob sees it.
- They show up in the Playlists library on practically every client.
- Entries point to the real library items, so watch status, resume and playback work normally.
- **Gotcha:** adding a `Series` (or any folder) expands it into **every episode** (`Playlist.GetPlaylistItems` → `Folder` → recursive children). Recommending a 10-season show adds about 200 entries. A workaround is to add only S01E01, but then the entry is called "Pilot", not the show's name.
- Entries have no metadata of their own, so a note ("watch this, the ending is wild") can't be attached to an entry. The sender can go in the playlist name ("From Alice"), and a note in the playlist overview.

**Collections (BoxSets)**
- Show series as a single poster, the way you'd want.
- Visible to **everyone** who can access the underlying library. They are not per-user.
- They can be made per-user by abusing tag rules: tag the collection `jr-for-bob` and have the plugin add that tag to every other user's `BlockedTags` (`BaseItem.IsParentalAllowed`). This works natively, but it is hacky. It also clutters the parental-control screen and can break when an admin edits a user's policy.
- Users need the "manage collections" permission to add to collections themselves, and that permission lets them edit *every* collection.

**Events a plugin can listen to:** `ILibraryManager.ItemUpdated`/`ItemAdded` (covers changes to playlists and collections), `IUserDataManager.UserDataSaved` (favorite/played). This lets "add to a special playlist" work as a *send* action from any client.

**Pop-up messages:** `ISessionManager.SendMessageCommand` (DisplayMessage). Only reaches sessions that are active, and support varies by client. Treat it as a bonus, not as the notification channel.

**Changes to the web UI** (third-party File Transformation / JS Injector / Home Screen Sections plugins):
- Allow a real "Recommend" button and a "Recommended for you" home row with sender and note.
- Only work in clients that run jellyfin-web: the browser, the Android phone app (a web wrapper), Jellyfin Media Player / Desktop, and probably webOS.
- **Do not** work on Android TV, Swiftfin (iOS/tvOS), Roku, Kodi, Infuse, Findroid or Streamyfin.
- They rely on the internals of jellyfin-web and break on web updates.

**Channels (`IChannel`):** can show content per user, but channel items are *copies*, not links to library items. Watch status isn't shared. Rejected.

**Libraries per user / .strm files:** the same duplicate-item problem, plus admin overhead. Rejected.

## Routes, ranked by UX for a 20-person server

### 1. Hybrid: plugin core, native playlist inbox, web send UI, external notifications ⭐ recommended
- The plugin stores recs (sender, recipients, item, note, time, seen/dismissed) in its own DB and exposes a REST API.
- **Receive (all clients):** the plugin keeps one playlist per recipient, "⭐ Recommended for you". It is owned by the recipient, newest first, and for a series holds the first unwatched episode. Optionally one playlist per sender instead ("From Alice") so the sender is visible natively.
- **Send:**
  - (a) A "Recommend" button with a user picker and note field, injected into jellyfin-web, which covers web, Android phone and desktop.
  - (b) A standalone `/JellyRecs` web page, served by the plugin, that works in any phone browser. People with TV-only apps use it from their phone.
  - (c) Fallback inside the native apps: an outbox playlist "📤 Share with everyone". Anything added to it is broadcast to everyone and then removed.
- **Notify:** Discord webhook / ntfy / email when you get a rec, plus a DisplayMessage to anyone currently online.
- **Downsides:** the most code, and the injected web UI needs maintenance on each jellyfin-web release. Users of native apps send through their phone browser.

### 2. Pure-native "playlist mailbox" (no custom UI at all)
- Every user gets two playlists the plugin manages: "📤 Recommend" (outbox) and "📥 Recommended to me" (inbox). Anything added to the outbox goes to everyone's inbox. A Discord/ntfy notification is optional.
- Targeting individuals needs a naming trick: the user creates a playlist named `@bob` and the plugin routes its items to Bob's inbox and clears it. This works on every client that can create and add to playlists. That is most of them, but support is weaker on Swiftfin and Roku.
- **Downsides:** no notes, clunky targeting, and the series-expansion problem. It is native everywhere, though, and the cheapest route to build. A solid MVP, and route 1 contains it anyway.

### 3. Public "<Name>'s Picks" collections (social feed, not DMs)
- Each user has a collection "Alice's Picks" that everyone can see. The plugin creates and maintains them, keeps a "🔥 Recently picked" collection of the latest N picks across all users, and sends a Discord/ntfy post for new picks.
- Native everywhere, and series show properly.
- **Downsides:** sending requires the manage-collections permission, which lets anyone edit any collection (fine among friends, not otherwise). Picks are public, with no direct "you should watch this". With 20 people this works well socially, but it is a different product from person-to-person recs.

### 4. Web-only rich UI (home rows, buttons, notes, inbox, reactions)
- The best UX of the four, but only on web-based clients. On an Android TV, Apple TV or Roku household it shows nothing. It fails the "all apps" requirement, so it should only be a layer on top of route 1.

### 5. Chat bot (Discord/Telegram) as the main interface
- `/rec @bob Severance "trust me"`, with library search, DMs, threads and reactions. It covers notes and discussion better than anything inside Jellyfin, and works on every device.
- **Downsides:** it lives outside Jellyfin, and the links it posts open the web client. Use it as the notification layer of route 1 rather than as the product.

## Recommendation

Build **route 1 in stages**:
1. Plugin core: storage, REST API, a playlist inbox per recipient, and the outbox/`@user` playlist conventions. This stage is route 2 and already works on every client.
2. Notifications: Discord webhook and ntfy first; SMTP later.
3. The standalone `/JellyRecs` send/inbox page, served by the plugin.
4. An optional injected "Recommend" button and home row for jellyfin-web.

Decisions needed before coding:
- **Inbox shape:** one "Recommended for you" playlist, or one per sender ("From Alice")?
- **Series:** first unwatched episode in the playlist, or the collection-plus-BlockedTags hack so series show as posters?
- **Notification channel** the group actually uses (Discord? WhatsApp isn't feasible without a bridge).
- **Target version:** 10.11.x (.NET 9). The next major release will need a rebuild.
