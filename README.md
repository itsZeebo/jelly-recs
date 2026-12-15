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

1. Get `Jellyfin.Plugin.FriendsRecommend.dll`, either from this repo's **Actions** tab (latest run → artifact `FriendsRecommend_1.0.0.0`) or by building it yourself:
   ```bash
   dotnet publish src/Jellyfin.Plugin.FriendsRecommend -c Release -o out
   ```
2. Copy it into a folder named `FriendsRecommend_1.0.0.0` inside Jellyfin's plugins directory:
   - Docker (official image): `/config/plugins/FriendsRecommend_1.0.0.0/`
   - Linux package: `/var/lib/jellyfin/plugins/FriendsRecommend_1.0.0.0/`
   - Windows: `%ProgramData%\Jellyfin\Server\plugins\FriendsRecommend_1.0.0.0\`
3. Restart Jellyfin.
4. **Dashboard → Plugins → Friends Recommend:**
   - set the collection name, the rule for pre-install favorites, and excluded users;
   - press **Preview** to see what would go in.

   The first sync runs automatically at startup. Press **Sync now** to run it again.

**Note:** the collection appears as soon as Jellyfin restarts with the plugin installed. With the default rule it contains the old favorites that people have watched. If you change the rule afterwards, the next sync adjusts the collection.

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
