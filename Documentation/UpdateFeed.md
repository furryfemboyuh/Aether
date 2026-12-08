# Update feed

The launcher learns about releases from one JSON file. It can live on any static host
(GitHub Pages, a release asset, S3) or on disk. With no feed configured, the launcher
uses the one shipped beside it in `feed/`, so a first install works offline apart from
the BepInEx download.

```json
{
  "launcher": {
    "version": "0.2.0",
    "changelog": "",
    "files": [
      { "path": "AetherLauncher.exe", "url": "launcher/AetherLauncher.exe", "sha256": "…", "size": 94913149 },
      { "path": "AetherLauncher",     "url": "launcher/AetherLauncher",     "sha256": "…", "size": 89285960 }
    ]
  },
  "client": {
    "version": "0.2.0",
    "minGameBuild": "",
    "changelog": "What changed, as plain text.",
    "files": [
      { "path": "Aether.Plugin.dll", "url": "files/Aether.Plugin.dll", "sha256": "…", "size": 6144 }
    ]
  }
}
```

- `url` may be absolute or relative to the manifest.
- `path` is where the file goes inside `BepInEx/plugins/Aether`. Absolute paths and
  paths containing `..` are rejected.
- `sha256` and `size` are checked for every file. A file that does not match is deleted
  and the install stops with the reason; nothing half-installed is left in the game.
- `minGameBuild`, when set, is the lowest Steam build id the client supports. On an
  older game the launcher refuses to install and says why.
- `launcher.files` is optional. When present and newer, the launcher offers to update
  itself: it downloads the file for the current platform, verifies it, swaps it in and
  asks for a restart.

## Publishing a release

```bash
scripts/pack-feed.sh 0.2.0 ./feed CHANGELOG.md
```

builds the client and writes `feed/manifest.json` and `feed/files/`. Upload the folder
and put the manifest's URL in the launcher under Settings → Updates.
`scripts/publish.sh 0.2.0` does the same and also builds the launcher for both
platforms with that feed bundled.

## How updates are applied

1. Each file downloads to `<name>.part` in the cache folder. An interrupted download
   resumes with an HTTP range request; a server that ignores ranges restarts it.
2. The finished file is hashed. A mismatch deletes it.
3. Only when every file is verified are they moved into the plugin folder, then
   `version.txt` is written last. A failure before that leaves the previous version
   working.
4. Profiles and settings live outside the game folder and are never touched.

BepInEx itself is not in the feed. Its version, URL and SHA-256 are pinned in
`BepInExInstaller.OfficialRelease`, so changing it is a code change that goes through
review.

## Publishing through GitHub releases

Set the repository once in `Directory.Build.props`:

```xml
<UpdateRepo>owner/name</UpdateRepo>
```

Launchers built after that read
`https://github.com/owner/name/releases/latest/download/manifest.json` whenever the feed
box in Settings is empty. If that address cannot be reached, the launcher logs a warning
and uses the feed shipped beside it. A feed typed into Settings is used alone.

To ship a version: bump `<Version>`, add a section to `CHANGELOG.md`, commit, push, then run

```bash
scripts/release.sh
```

It builds the client, writes a manifest whose files point at that release's own download
addresses, and creates the release `v<version>` with `gh`. `scripts/release.sh --dry-run`
shows what would be uploaded. The repository must be public: the launcher downloads
without signing in.
