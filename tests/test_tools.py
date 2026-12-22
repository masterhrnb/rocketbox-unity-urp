"""Offline tests for tools/fetch.py and tools/prepare_rocketbox.py (no network, no Rocketbox files)."""
import importlib.util
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
TOOLS = ROOT / "tools"


def load(name):
    spec = importlib.util.spec_from_file_location(name, TOOLS / f"{name}.py")
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod


class Smoke(unittest.TestCase):
    def test_python_compiles(self):
        for p in sorted(ROOT.rglob("*.py")):
            with self.subTest(p=p.name):
                compile(p.read_text(encoding="utf-8"), str(p), "exec")

    def test_fetch_help(self):
        r = subprocess.run([sys.executable, "-I", str(TOOLS / "fetch.py"), "--help"],
                           capture_output=True, text=True, stdin=subprocess.DEVNULL, timeout=60)
        self.assertEqual(r.returncode, 0, r.stderr)


class FetchSelect(unittest.TestCase):
    def setUp(self):
        self.fetch = load("fetch")
        self.files = {p: {"sha": "0", "size": 1} for p in [
            "LICENSE.md",
            "Assets/Avatars/Adults/Male_Adult_10/Export/Male_Adult_10.fbx",
            "Assets/Avatars/Adults/Male_Adult_10/Textures/m024_body_color.tga",
            "Assets/Avatars/Children/Male_Child_01/Export/Male_Child_01.fbx",
            "Assets/Animations/all_animations_max_motextr_xy/m_walk_neutral.max.fbx",
            "Assets/Animations/all_animations_max_motextr_static/m_walk_neutral.max.fbx",
        ]}

    def test_avatar_and_match(self):
        got = self.fetch.select(self.files, ["Male_Adult_10"], [], ["Export/*"])
        self.assertEqual(got, ["Assets/Avatars/Adults/Male_Adult_10/Export/Male_Adult_10.fbx", "LICENSE.md"])

    def test_anim_folder(self):
        got = self.fetch.select(self.files, [], ["xy/m_walk_neutral"], [])
        self.assertIn("Assets/Animations/all_animations_max_motextr_xy/m_walk_neutral.max.fbx", got)
        self.assertNotIn("Assets/Animations/all_animations_max_motextr_static/m_walk_neutral.max.fbx", got)

    def test_unknown_avatar_exits(self):
        with self.assertRaises(SystemExit):
            self.fetch.select(self.files, ["Nobody_01"], [], [])


try:
    import numpy  # noqa: F401
    from PIL import Image
    HAVE_IMAGING = True
except ImportError:
    HAVE_IMAGING = False


@unittest.skipUnless(HAVE_IMAGING, "needs numpy and pillow")
class Prepare(unittest.TestCase):
    def make_src(self, root: Path):
        av = root / "Assets/Avatars/Adults/Test_Adult_01"
        (av / "Export").mkdir(parents=True)
        (av / "Export/Test_Adult_01.fbx").write_bytes(b"fake fbx")
        (av / "Textures").mkdir()
        for part, color in (("head", (200, 150, 110, 255)), ("body", (40, 60, 160, 255))):
            Image.new("RGBA", (64, 64), color).save(av / f"Textures/t001_{part}_color.tga")
            Image.new("RGBA", (64, 64), (128, 128, 255, 255)).save(av / f"Textures/t001_{part}_normal.tga")
        Image.new("RGBA", (64, 64), (30, 20, 10, 128)).save(av / "Textures/t001_opacity_color.tga")
        an = root / "Assets/Animations/all_animations_max_motextr_xy"
        an.mkdir(parents=True)
        (an / "m_walk_neutral.max.fbx").write_bytes(b"fake anim")
        (root / "LICENSE.md").write_text("MIT")

    def run_prepare(self, *extra):
        with tempfile.TemporaryDirectory() as d:
            src, out = Path(d) / "src", Path(d) / "out"
            self.make_src(src)
            r = subprocess.run([sys.executable, str(TOOLS / "prepare_rocketbox.py"), str(src), str(out), *extra],
                               capture_output=True, text=True, timeout=120)
            self.assertEqual(r.returncode, 0, r.stderr)
            return sorted(p.relative_to(out).as_posix() for p in out.rglob("*") if p.is_file())

    def test_default(self):
        files = self.run_prepare()
        tex = "Avatars/Test_Adult_01/Textures/"
        for f in ["LICENSE.md", "Animations/m_walk_neutral.fbx", "Avatars/Test_Adult_01/Test_Adult_01.fbx",
                  tex + "t001_body_color.jpg", tex + "t001_body_mask.png", tex + "t001_head_color.jpg",
                  tex + "t001_head_mask.png", tex + "t001_opacity_color.png", tex + "t001_body_normal.jpg"]:
            self.assertIn(f, files)
        self.assertFalse(any("_gray" in f or "_uniform" in f for f in files))

    def test_only_named_avatar_skips_animations(self):
        files = self.run_prepare("Test_Adult_01", "--example-recolor")
        self.assertNotIn("LICENSE.md", files)
        self.assertNotIn("Animations/m_walk_neutral.fbx", files)


if __name__ == "__main__":
    unittest.main()
