# Friends Recommend: a Jellyfin plugin

Turns everyone's **favorites** into one shared, **anonymous** collection, "Friends Recommend". Tap the heart on a movie or series you loved, and it shows up for everyone on the server. It works in every Jellyfin app (web, Android, Android TV, iOS/tvOS, Roku, Kodi, Infuse…), because it only uses the heart button and collections, which every app already supports.

Requires **Jellyfin 12.4** (.NET 10).

## How it decides what goes in

| Favorite | Counts? |
|---|---|
| Movie or series favorited **after** the plugin was installed | Yes, watched or not |
| Movie or series favorited **before** install | Only if that person watched it (a movie played, or at least one episode of a series). Configurable. |
| Episode or season favorite | Never. Only a favorited series counts. |
| Favorite from an excluded user | Never |

- **Launch = the first sync after install.** At that moment the plugin snapshots everyone's existing favorites. If someone un-favorites an old favorite and favorites it again later, it counts as a new one.
- **Order:** titles favorited by the most people come first, then the newest. The order is the same for everyone. Every app marks titles you've already watched with a checkmark.
- **Anonymous:** the collection never shows who favorited what, and neither does the admin preview, which only shows counts.
- **Updates:** about 15 seconds after any favorite or watched change, plus a full rebuild at startup and every 6 hours (Dashboard → Scheduled Tasks → "Rebuild Friends Recommend collection").
- The collection isn't created until it has at least one title.

### Why there's no per-person "unwatched first"
Jellyfin collections can sort by "unplayed" for each user, but in Jellyfin 12.4 (and on current master) `IsPlayedComparer` and `IsUnplayedComparer` both register as `ItemSortBy.IsUnplayed`. In testing that put **watched** titles first. Until Jellyfin fixes that, the plugin uses the order above.

## Install

1. In Jellyfin, go to **Dashboard → Plugins → Repositories**, click **+**, and add:
   - **Name:** `Friends Recommend`
   - **URL:** `https://github.com/itsZeebo/jelly-recs/releases/latest/download/manifest.json`
2. Go to **Catalog**, open **Friends Recommend**, click **Install**, then restart Jellyfin.
3. Go to **Dashboard → Plugins → Friends Recommend**:
   - set the collection name, the rule for pre-install favorites, and excluded users;
   - press **Preview** to see what would go in.

   The first sync runs automatically at startup. Press **Sync now** to run it again.

Updates appear in the Catalog like any other plugin.

**Note:** the collection appears as soon as Jellyfin restarts with the plugin installed. With the default rule it contains the old favorites that people have watched. If you change the rule afterwards, the next sync adjusts the collection.

### Manual install
Download `friends-recommend_<version>.zip` from [Releases](https://github.com/itsZeebo/jelly-recs/releases). Unzip it into `<jellyfin data>/plugins/FriendsRecommend_<version>/` and restart Jellyfin. On the official Docker image, the data folder is `/config`.

## Releasing
Run the `release` workflow from the Actions tab with a version such as `1.0.1.0`, or push a tag such as `v1.0.1.0`. The workflow then:
1. runs the tests;
2. builds the zip;
3. adds the new version to `manifest.json`, keeping every previous version;
4. publishes a GitHub release containing both files.

Jellyfin reads the manifest from the latest release.

## Tell your users
> Hearting a movie or show now recommends it to everyone, anonymously. Check the **Friends Recommend** collection for what others loved. Saw something outside Jellyfin and loved it? Heart it too.

People who used the heart as a "watch later" list should switch to a private playlist.

## Development

```bash
dotnet test                 # unit tests (rules, snapshot store)
```

End-to-end testing was done against a real Jellyfin 12.4 server built from source:
- the pre-install rule, ignored episode favorites, and event-driven updates;
- un-favorite then favorite again, the ordering, excluded users, and admin-only endpoints;
- restart persistence.

Layout:
- `Core/`: pure rules (`RecommendationRules`) and JSON state (launch snapshot, first-seen times), unit tested.
- `Services/CollectionSyncService.cs`: gathers favorites and keeps the collection in sync.
- `Services/FavoriteListener.cs`: reacts to favorite and watched changes (debounced).
- `Tasks/SyncCollectionTask.cs`: the startup and 6-hourly rebuild.
- `Api/FriendsRecommendController.cs`: admin-only `GET /FriendsRecommend/Preview` and `POST /FriendsRecommend/Sync`.
- `Configuration/`: settings and the dashboard page.
- `scripts/favorites_report.py`: a one-off read-only report of how each user uses favorites.
- `scripts/make_manifest.py`: builds the plugin repository manifest (used by the release workflow).
