# Content release guide

How content gets from DojoAddressableCreator into the game. This builds on Bob's content versioning (ClickUp 14ze67xfaj9: creator #19 and #20, DojoAddressables #1 and #2, dojo-game-app #148 and #149).

## Build rules
These hold on every workstation. Follow them in order.

1. **Build from `main_development`.** The content must be merged there first. Build from an up-to-date checkout of it, or from your ticket branch made from it.
2. **No localhost.** Don't switch on a local web server or set the game to Localhost to test content. Publish it, then test it in the game on **Remote**.
3. **Build only into DojoAddressables.** The Builder's **Release folder** is the `development/` folder of your own clone of `HiroLabz/DojoAddressables`, on branch `main`. Nothing else is accepted.
4. **Let GitHub count.** The next version is GitHub's published version plus one, never what your own folder says. Press **Check** before you build and do what it asks first:
   - **Update from GitHub:** someone published since you last pulled.
   - **Discard the changes in development/:** files in that folder were changed by hand.
   - **Publish / Discard version n:** you built a version that isn't published yet.
5. **Process, then Build.** **Process Addressable Folder** alone builds nothing. Press **Build** after it.
6. **Never commit or push DojoAddressables by hand.** Build commits the release as "Content version n". **Publish** pushes it, and the push is the release.
7. **Check the upload.** Publish starts the **Deploy Addressables to S3** run in DojoAddressables' Actions. It must succeed before the content is live.
8. **Test in the game before any PR.** Source **Remote**, press **CLEAR ALL**, then Play. The Console shows `content version <n>`, and the new content should load. Open the PRs for the creator and game code only after that.
9. **If someone beats you to it,** GitHub refuses your push. **Discard version n**, then Build again: it becomes the next version.
10. **Explain a size change before calling it a bug.** A smaller release can be expected, for example when prefabs are retired from `Assets/Process`. Check that folder's git history first.
11. **Never commit `RootLifetimeScope` set to Localhost** in dojo-game-app.
12. **Keep the scripting define symbols as committed** in both projects' Player Settings (see *Scripting define symbols*).

## Set up a workstation (once)
1. Clone `https://github.com/HiroLabz/DojoAddressables` anywhere you like. Keep it on `main`.
2. Open DojoAddressableCreator in Unity: **Tools ▸ Dojo ▸ Addressables ▸ 5. Addressable Builder**.
3. In **Release folder**, press **Browse** and choose the clone's `development/` folder. The path is saved for this machine only (EditorPrefs), so every workstation picks its own.
4. Press **Check**. The window should show the version published on GitHub and the version Build will make.
5. Check the scripting define symbols in both projects (see below).

Git must be on the PATH and signed in to GitHub with push rights to DojoAddressables: the Builder runs `git` itself.

## Scripting define symbols
Set in **Edit ▸ Project Settings ▸ Player ▸ Other Settings ▸ Scripting Define Symbols**. They are committed in `ProjectSettings/ProjectSettings.asset`, so every workstation gets them from git. Don't change them for local testing. Check them on a new workstation, and after a pull that touches `ProjectSettings.asset`.

**DojoAddressableCreator** (this project):

| Platform | Symbols |
| --- | --- |
| Every platform | `UNITY_POST_PROCESSING_STACK_V2` |

Content builds need no symbol of their own. Don't add any.

**dojo-game-app** (the game you test the content in):

| Platform | Symbols |
| --- | --- |
| Standalone (Windows) | `DOJO_SERVER_STAGING;TESTING_PHASE` |

| Symbol | What it does |
| --- | --- |
| `DOJO_SERVER_STAGING` | The build talks to the staging SpacetimeDB server (the prefab's Staging Host). **Tools ▸ Dojo ▸ Build ▸ Windows (staging server)** adds it to the build even if the project lacks it. |
| `DOJO_SERVER_PRODUCTION` | The build talks to the production server. Not in the project today: production builds only. |
| *(neither)* | The build talks to a SpacetimeDB server on the same PC (Local). |
| `TESTING_PHASE` | The game saves its connection token in PlayerPrefs, for the testers' clear-cache app. A build without it loses nothing: every connect signs in fresh. |

In the Editor, **Tools ▸ Dojo ▸ Server** picks the server for Play on your machine only (EditorPrefs), without touching the symbols. **Build's own** follows the symbols above.

## Publish a release
1. Get the content onto `main_development` (rule 1) and check it out.
2. Open **5. Addressable Builder** and press **Check**. Do whatever it asks first (rule 4).
3. **Process Addressable Folder**, then **Build (version n)**.
4. **Publish version n**. Then watch the **Deploy Addressables to S3** run in DojoAddressables' Actions until it succeeds.
5. Test it in the game (rule 8).

## How it works
- **One tool:** Tools ▸ Dojo ▸ Addressables ▸ **5. Addressable Builder**.
  - **Process Addressable Folder** runs the Addressable Generator over every pack in `Assets/Process`, `default` first.
  - **Build** builds the content as the next version straight into the Release folder and commits it.
  - **Publish** pushes that commit to DojoAddressables `main`.
- **Every release is numbered:** 0 first, then +1 each time. The number comes from `development/version.json` on GitHub's `main`, so every machine counts the same.
- **One flat folder, one release:** `version.json`, `catalog_<n>.bin`, its `.hash` and every bundle sit together in `development/`. There are no `v<n>/` folders.
  - Build copies the new files in and checks them, then writes `version.json`.
  - Only then does it remove the files of earlier builds, so the folder never holds more than one release.
  - If anything fails, `version.json` and the files already there are left as they were, and a popup says why.
- **The game reads `version.json` first:**
  - Same version as last time: it keeps its cached bundles.
  - Higher version: it clears the cache and downloads the new catalogue and bundles from the same folder.
  - Lower version, or a missing or unreadable `version.json`: an error and the Retry popup.
- **The publish** (a push to DojoAddressables `main`) refuses a release with anything missing, a skipped or lower number, or a changed republish of the same number. It reads the published version from the CDN, so the deploy role needs no read access to S3.

## New assets from Harold
Harold puts new 3D assets on the creator branch `development/bob/3dDump`. It's an asset store only: never merge it.
1. Pull the files you need into your working branch: `git checkout origin/development/bob/3dDump -- <files>`.
2. Run **Tools ▸ Dojo ▸ Content ▸ 1. Build MVP Kit Prefabs**. If a name needs changing, give it its own name in `MvpKitImporter.Renamed`. The MVP elevator keeps `default_elevator_mvp`: saved worlds use that address.
3. Run the Addressable Generator. Then add the new address to both MVP kit lists: **Tools ▸ Dojo ▸ Content ▸ 2. Update MVP Scene Inventory** does `RuntimeMVP`'s, and `Game.unity`'s `worldSettings.inventoryOnly` in dojo-game-app is edited by hand.
4. Give the new items their player-facing names in **Tools ▸ Dojo ▸ Addressables ▸ Item Display Names**.
5. Publish it as the next release (see *Publish a release*), then test it in the game.

## Content tools
Everything for making content is under **Tools ▸ Dojo ▸ Content**:
- **Builder (World, Assets, Rooms)**: one window for building the default world from scratch, adding new pieces to the kit and promoting rooms. See `World-Builder-Guide.md`.
- **1. Build MVP Kit Prefabs** and **2. Update MVP Scene Inventory**: Harold's models into the default pack, and the MVP scene's inventory list.
- **3. Export World To Pack**: the world last saved becomes `default/World/world_mvp`, the world new players start in.
- **Rooms ▸**: Mark Room Openings, Check Room Openings, Promote Room To Pack, Generate Room Thumbnails.

The old (pre-MVP) assets were deleted on 18 Nov: the first kit's pieces and rooms, its default world, the `_old` packs and the OfficeEssentialsPack. The one-off UI builders went with them. Everything is still in git at the tag `fallback/pre-mvp-cleanup`, in this repo, dojo-game-app and DojoAddressables. The strawberry pack and the area locator pin (`default_dojo_animated_pin`) were kept.
