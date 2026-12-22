# rocketbox-unity-urp

Bring [Microsoft Rocketbox](https://github.com/microsoft/Microsoft-Rocketbox) avatars into **Unity 6 + URP** as
**Humanoid** characters, ready to use as pedestrians / background people.

Rocketbox ships an import script (`FixRocketboxMaxImport.cs`) for the Built-in pipeline only. This repository adds:

| Part | What it does |
|---|---|
| `tools/fetch.py` | Downloads only the avatars and animations you pick (the full Rocketbox repo is several GB). Verifies every file against its git blob SHA-1; re-running resumes. |
| `tools/prepare_rocketbox.py` | Resizes the 2048 TGA textures to 1024 JPG/PNG, builds tint masks (hair on the head, clothes on the body), copies the FBX and clips. |
| `RocketboxImport` (Editor) | Import settings: Humanoid, looping clips, rotation / height baked into the pose, texture types and sizes. |
| `RocketboxSetup` (Editor) | Creates URP Lit materials (hair / clothing tint through the detail map), a 16x16 tint palette and a `RocketboxCatalog` asset. |
| `PersonLook` (Runtime) | One component per person: random body for a role, tinted materials, idle/walk blend by speed (no foot sliding), gestures, look-at, detail levels. |
| `PeopleShot` (Editor) | Batchmode screenshot of 30 people for a quick visual check. |

**No Rocketbox files are included.** You download them yourself with `fetch.py`.

## Requirements

- Unity 6 (tested with 6000.3) and URP 17
- Python 3.9+ for `fetch.py` (standard library only)
- Python 3.9+ with `numpy` and `pillow` for `prepare_rocketbox.py` (e.g. via [uv](https://docs.astral.sh/uv/))
- Network access to GitHub (the GitHub API is used without login: 2 calls per run, limit 60/hour)

## Install

1. Clone this repository (for the Python tools):
   ```sh
   git clone https://github.com/masterhrnb/rocketbox-unity-urp.git
   ```
2. Add the Unity package, either
   - **Package Manager > Add package from git URL**:
     `https://github.com/masterhrnb/rocketbox-unity-urp.git?path=/com.masterhrnb.rocketbox-urp`
   - or copy the `com.masterhrnb.rocketbox-urp` folder into your project's `Packages/` folder.

## Usage

```sh
cd rocketbox-unity-urp

# 1. See what exists
python3 tools/fetch.py --list avatars
python3 tools/fetch.py --list anims          # folder/name, e.g. xy/m_walk_neutral

# 2. Fetch a few avatars plus the 14 clips the catalog uses
python3 tools/fetch.py --out rocketbox-src \
    --avatar Male_Adult_10 --avatar Female_Adult_03 --avatar Children/Male_Child_01 \
    --match 'Export/*' --match 'Textures/*' --catalog-anims

# 3. Prepare them into your Unity project (default root: Assets/Rocketbox)
uv run --no-project --with numpy --with pillow python tools/prepare_rocketbox.py \
    rocketbox-src /path/to/YourProject/Assets/Rocketbox --preview preview/
```

Then in Unity (the import settings are applied automatically when the files are imported):

- Menu **Tools > Rocketbox URP > Build Materials and Catalog**, or in batchmode:
  ```sh
  Unity -batchmode -quit -projectPath . -executeMethod RocketboxUrp.Editor.RocketboxSetup.Run
  ```
- Spawn people from your own code:
  ```csharp
  using RocketboxUrp;

  var look = PersonLook.Create(PersonKind.Adult, seed: 42, parent: transform);
  look.transform.position = new Vector3(0, 0, 5);
  look.SetMotion(1.3f);              // walk at 1.3 m/s (0 = idle). Your code moves the transform.
  look.PlayGesture(PersonGesture.Wave); // while standing
  ```
- Visual check (needs graphics; not `-nographics`):
  ```sh
  PEOPLE_SHOT=$PWD/people.png Unity -batchmode -quit -projectPath . -executeMethod RocketboxUrp.Editor.PeopleShot.Run
  ```

### Configuration

| What | Where |
|---|---|
| Root folder of the prepared files | `ProjectSettings/RocketboxUrpSettings.json`: `{ "root": "Assets/ThirdParty/Rocketbox" }` (default `Assets/Rocketbox`). The catalog goes to `<root>/Resources/RocketboxCatalog.asset`. |
| Which roles a body plays | `RocketboxSetup.KnownKinds` (known avatars) and `RocketboxSetup.GuessKinds` (others, from the name) |
| Heights per role, hair tint rules | `PeopleStyle.Current` (set it before creating people). `PeopleStyle.Default` keeps heights near the originals and hair untouched. |
| Clips | `RocketboxSetup.Run` (`Clip("...")`), `CATALOG_ANIMS` in both Python tools |

### Optional example: recolor for a Japanese street scene

`prepare_rocketbox.py --example-recolor` darkens hair to black / dark brown, warms skin slightly, mutes loud clothing,
and adds gray-hair (`Business_Female_03`, `Female_Adult_02`) and navy school-uniform (`Female_Adult_02`) variants.
Use it with `PeopleStyle.Current = PeopleStyle.JapanExample;` (shorter heights, dark hair palette).
It is an example of how to adapt the look; edit the constants in the "Optional example recolor" section for your own setting.

## Limitations

- Only the 14 catalog clips are wired into `PersonLook` (walk, slow walk, idle, talk, listen, wave, turn 180; male and female).
  Missing clips leave empty slots (bodies then stand still or use the normal walk).
- Movement is up to you: `PersonLook` animates in place and never moves its transform (root motion is not used).
- The tint masks are found with color heuristics on the head and body textures; some avatars may need tweaks (`--preview` shows them).
- `_facial` FBX variants and blend shapes are not used.
- Checked in a new empty project with Unity 6000.3.30f1 + URP 17.3.0 on macOS: one avatar (`Male_Adult_10`) with
  walk and idle imported, catalog built and `PeopleShot` rendered, both with the package embedded in `Packages/` and
  installed from the git URL. Other avatars, the `--example-recolor` variants, a custom root folder and other
  platforms have not been checked in a clean project.

## Tests

```sh
uv run --no-project --with numpy --with pillow python -m unittest discover -s tests
# without numpy/pillow the prepare tests are skipped
```

## Credits

- Avatars and animations: [Microsoft Rocketbox](https://github.com/microsoft/Microsoft-Rocketbox), MIT License, Copyright (c) 2020 Microsoft.
  Not included here; see [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). When you ship them, include Rocketbox's `LICENSE.md`.

## License

The code in this repository is MIT. See [LICENSE](LICENSE).

---

## 日本語 (概要)

Microsoft Rocketbox の人のモデルを Unity 6 + URP に Humanoid として取り込む一式です。`tools/fetch.py` で選んだ人と動きだけを取り (blob SHA-1 で照合)、`tools/prepare_rocketbox.py` でテクスチャを 1024 に縮めて髪と服の色替えの印を作り、Unity のパッケージ (`com.masterhrnb.rocketbox-urp`) が取り込みの設定・URP Lit の材質・目録・実行時の見た目 (`PersonLook`) を受け持ちます。素材 (FBX・テクスチャ) は同梱しません。日本の街向けの色替え (`--example-recolor` と `PeopleStyle.JapanExample`) は任意の例です。コードは MIT、Rocketbox の素材は Microsoft の MIT ライセンスに従ってください。
