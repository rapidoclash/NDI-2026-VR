# Museum game (Unity)

Unity 6000.5.4f1, URP. The rooms, the anchors and the content in
`Assets/Museum/Rooms/` and `Assets/Museum/Resources/` are written by the
Blender export (`blender/README.md`, "Game export"): never edit them by hand,
re-run the export. Room GLBs and pictures are stored with Git LFS.

| Folder | Role |
|---|---|
| `Assets/Museum/Rooms/` | One GLB per room (baked textures, anchors `item:<id>`, `node:<id>`, `slot`) and `anchors.json` |
| `Assets/Museum/Resources/Data/` | Copies of `src/data/museum.json` and `src/data/rooms/<id>.json` |
| `Assets/Museum/Resources/Images/` | Item pictures as PNG |
| `Assets/Museum/Scripts/Data/` | `Museum.Data`: the only reader of the content (`MuseumLoader`), and `AnchorCheck` |
| `Assets/Museum/Scripts/Editor/` | Editor menus (`Museum/Check content`) |
| `Assets/Museum/Tests/Editor/` | EditMode tests |
| `Assets/Settings/` | URP assets (PC and mobile) |

Tests, from the repository root (WSL):

```bash
"/mnt/d/Unity/Hub/Editor/6000.5.4f1/Editor/Unity.exe" -batchmode -nographics \
  -projectPath "$(wslpath -w game)" -runTests -testPlatform EditMode \
  -testResults "$(wslpath -w game/Logs/tests.xml)"
```
