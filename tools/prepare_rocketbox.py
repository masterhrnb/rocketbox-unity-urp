"""Prepare Microsoft Rocketbox avatars for Unity before import: smaller textures and tint masks.

  uv run --no-project --with numpy --with pillow python tools/prepare_rocketbox.py \
      <fetched rocketbox folder> <Unity project>/Assets/Rocketbox [Avatar_Name ...] [--preview <dir>] [--example-recolor]

Default (no recolor):
- Copies each avatar's FBX (skeleton version from Export/, no _facial) and resizes its TGA textures (2048) to 1024:
  color maps as JPG, hair / eyelash cards (opacity) as PNG. Specular maps are not used.
- Makes the masks used for runtime tinting (512 grayscale PNG): head = hair, body = clothes (everything that is not skin).
- Copies every fetched animation clip (Assets/Animations/**.max.fbx -> Animations/<name>.fbx) and LICENSE.md.
- Without avatar names, all avatars found in the source are processed. With names, only those are processed and
  animations / LICENSE.md are not copied.

--example-recolor (optional example, tuned for a Japanese street scene):
- Darkens hair towards black / dark brown, warms skin slightly, mutes saturated clothing.
- Adds gray-hair variants (*_gray) for GRAY_VARIANTS and a navy school-uniform variant (*_uniform) for UNIFORM_VARIANTS.
- Pair it with PeopleStyle.Current = PeopleStyle.JapanExample in Unity.
"""
import argparse
import shutil
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter

SIZE = 1024
MASK = 512

# Avatars with no real hair on the head texture (bald): their hair mask is empty.
NO_HAIR = {"Business_Male_07"}

# Clips the Unity catalog (RocketboxSetup.cs) looks for, with the folder to prefer when a name exists in several.
CATALOG_ANIMS = {
    "m_walk_neutral": "xy", "f_walk_neutral": "xy", "m_walk_slow_01": "xy", "f_walk_slow_01": "xy",
    "m_idle_neutral_01": "static", "f_idle_neutral_02": "static",
    "m_gestic_talk_neutral_01": "static", "f_gestic_talk_neutral_01": "static",
    "m_gestic_listen_accept_01": "static", "f_gestic_listen_accept_01": "static",
    "m_wave_01": "static", "f_wave_01": "static", "m_turn_left_180": "xyz", "f_turn_left_180": "xyz",
}


def load(p: Path, size=SIZE) -> np.ndarray:
    im = Image.open(p)
    im.load()
    im = im.convert("RGBA").resize((size, size), Image.LANCZOS)
    return np.asarray(im).astype(np.float32) / 255.0


def lum(c):
    return c[..., 0] * 0.299 + c[..., 1] * 0.587 + c[..., 2] * 0.114


def chroma(c):
    s = c[..., :3].sum(-1, keepdims=True) + 1e-4
    return c[..., :3] / s


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def skin_ref(head):
    """Median color of the face center on the head texture."""
    h = head.shape[0]
    box = head[int(h * 0.30):int(h * 0.45), int(h * 0.44):int(h * 0.56), :3].reshape(-1, 3)
    return np.median(box, axis=0)


def skin_score(img, ref, sigma=0.055):
    """Skin likelihood 0..1 (closeness to the face-center color)."""
    d = np.linalg.norm(chroma(img) - chroma(ref[None, None, :]), axis=-1)
    lr = lum(ref[None, None, :])
    l = lum(img)
    return np.exp(-(d / sigma) ** 2) * smooth(0.22 * lr, 0.45 * lr, l)


def blur(m, r=2.0):
    im = Image.fromarray((np.clip(m, 0, 1) * 255).astype(np.uint8))
    return np.asarray(im.filter(ImageFilter.GaussianBlur(r))).astype(np.float32) / 255.0


def hair_region(h):
    """Where hair can be on the head texture (top 60 % and the lower-right ponytail area), minus mouth / eye parts and the face."""
    y, x = np.mgrid[0:h, 0:h] / h
    region = (y < 0.62) | ((x > 0.55) & (y > 0.70))
    region &= ~((x < 0.34) & (y > 0.66))
    face = ((x - 0.5) / 0.135) ** 2 + ((y - 0.37) / 0.16) ** 2
    chin = ((x - 0.5) / 0.20) ** 2 + ((y - 0.53) / 0.10) ** 2  # under the chin / neck shadow
    return region.astype(np.float32) * smooth(0.8, 1.15, face) * smooth(0.8, 1.2, chin)


def hair_mask(head, ref):
    """Hair mask: inside the hair region, pixels clearly darker than skin or not skin-colored (blond, brown)."""
    lr = float(lum(ref[None, None, :])[0, 0])
    dark = 1 - smooth(0.36 * lr, 0.60 * lr, lum(head))
    other = 1 - skin_score(head, ref, sigma=0.035)
    m = smooth(0.15, 0.55, np.maximum(dark, other))  # fill uneven hair towards 1
    return blur(m * hair_region(head.shape[0]), 1.2)


def save_rgb(a, p: Path, q=90):
    Image.fromarray((np.clip(a[..., :3], 0, 1) * 255 + 0.5).astype(np.uint8), "RGB").save(p, quality=q, subsampling=0)


def save_rgba(a, p: Path):
    Image.fromarray((np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8), "RGBA").save(p, optimize=True)


def save_mask(m, p: Path):
    im = Image.fromarray((np.clip(m, 0, 1) * 255 + 0.5).astype(np.uint8), "L").resize((MASK, MASK), Image.LANCZOS)
    im.save(p, optimize=True)


# ---------------------------------------------------------------------------------------------
# Optional example recolor (--example-recolor), tuned for a Japanese street scene.
# Change or drop these for your own setting.

KEEP_HAIR = {"Business_Male_07", "Male_Adult_03"}   # gray / white hair: do not darken
GRAY_VARIANTS = ("Business_Female_03", "Female_Adult_02")  # extra gray-hair versions (elderly women)
UNIFORM_VARIANTS = ("Female_Adult_02",)  # navy sweater and skirt (school uniform stand-in)
SKIN_TARGET = np.array([0.415, 0.332, 0.253])  # chromaticity (r, g, b / sum) of a light, slightly yellow skin
HAIR_CHROMA = np.array([0.385, 0.330, 0.285])  # chromaticity of black to dark brown hair
NAVY = np.array([0.16, 0.19, 0.30])


def darken_hair(c, m, med, target=0.085):
    """Hair towards black / dark brown. Dark hair stays; only light hair (blond, brown) is darkened. Keeps the pattern."""
    k = min(1.0, target / max(med, 1e-3))
    rgb = c[..., :3]
    s = rgb.sum(-1, keepdims=True) * k
    ch = chroma(c)
    ch = ch + (HAIR_CHROMA[None, None, :] - ch) * (0.4 if k > 0.9 else 0.8)
    dark = ch * s
    return rgb * (1 - m[..., None]) + dark * m[..., None]


def gray_hair(c, m, med):
    """Salt-and-pepper gray."""
    l = lum(c)
    rel = np.clip(l / max(med, 1e-3), 0, 3)
    g = np.clip(0.20 + 0.24 * rel, 0, 0.7)
    gray = np.stack([g * 1.0, g * 0.98, g * 0.95], -1)
    return c[..., :3] * (1 - m[..., None]) + gray * m[..., None]


def warm_skin(c, s, amount=0.55):
    """Skin slightly more yellow (brightness kept)."""
    l = c[..., :3].sum(-1, keepdims=True)
    ch = chroma(c)
    tgt = ch + (SKIN_TARGET[None, None, :] - ch) * amount
    out = np.clip(tgt * l * 1.06, 0, 1)  # a little brighter
    return c[..., :3] * (1 - s[..., None]) + out * s[..., None]


def calm_clothes(c, m, smax=0.30):
    """Reduce saturation of loud clothing (hue and brightness kept)."""
    rgb = c[..., :3]
    mx = rgb.max(-1, keepdims=True)
    mn = rgb.min(-1, keepdims=True)
    sat = (mx - mn) / (mx + 1e-4)
    k = np.where(sat > smax, smax / (sat + 1e-4), 1.0)
    out = mx - (mx - rgb) * k
    return rgb * (1 - m[..., None]) + out * m[..., None]


def uniform(rgb, cloth):
    """Female_Adult_02 body: turn the cream sweater and denim skirt navy. Shirt (bluish white) and shoes stay."""
    h = rgb.shape[0]
    y, x = np.mgrid[0:h, 0:h] / h
    l = lum(rgb)
    skirt = ((x < 0.33) | (x > 0.67)) & (y > 0.49) & (y < 0.77)
    sweater = (rgb[..., 0] >= rgb[..., 2] - 0.01) & (l > 0.45) & ~skirt
    m = (np.where(skirt | sweater, 1.0, 0.0) * cloth).astype(np.float32)
    m = blur(m, 1.0)
    rel = np.clip(l / max(float(np.median(l[m > 0.5])) if (m > 0.5).any() else 0.5, 1e-3), 0, 2)
    navy = NAVY[None, None, :] * rel[..., None] ** 1.2
    return rgb * (1 - m[..., None]) + navy * m[..., None]

# ---------------------------------------------------------------------------------------------


def find_avatars(src_root: Path):
    """{name: folder} for every avatar that has an Export/<name>.fbx."""
    out = {}
    for fbx in sorted((src_root / "Assets/Avatars").glob("*/*/Export/*.fbx")):
        d = fbx.parent.parent
        if fbx.stem == d.name:
            out[d.name] = d
    return out


def process(name, sd: Path, out_root: Path, preview, recolor):
    od = out_root / "Avatars" / name
    (od / "Textures").mkdir(parents=True, exist_ok=True)
    shutil.copy2(sd / "Export" / f"{name}.fbx", od / f"{name}.fbx")
    t = sd / "Textures"
    colors = sorted(t.glob("*_body_color.tga"))
    if not colors:
        sys.exit(f"{name}: no *_body_color.tga in {t}")
    pre = colors[0].name.split("_")[0]
    head = load(t / f"{pre}_head_color.tga")
    body = load(t / f"{pre}_body_color.tga")
    ref = skin_ref(head)

    # head: hair mask (and recolor)
    hair = hair_mask(head, ref)
    if name in NO_HAIR:
        hair *= 0.0
    hair_med = float(np.median(lum(head)[hair > 0.7])) if (hair > 0.7).any() else 0.15
    head_rgb = head[..., :3]
    if recolor:
        head_rgb = warm_skin(head, skin_score(head, ref) * (1 - hair))
        if name not in KEEP_HAIR:
            head_rgb = darken_hair(np.concatenate([head_rgb, head[..., 3:]], -1), hair, hair_med)
    save_rgb(head_rgb, od / "Textures" / f"{pre}_head_color.jpg")
    save_mask(hair, od / "Textures" / f"{pre}_head_mask.png")

    # body: clothing mask (and recolor)
    bs = skin_score(body, ref)
    cloth = blur(1 - bs, 1.0)
    body_rgb = body[..., :3]
    if recolor:
        body_rgb = warm_skin(body, bs)
        body_rgb = calm_clothes(np.concatenate([body_rgb, body[..., 3:]], -1), cloth)
        if name in UNIFORM_VARIANTS:
            save_rgb(uniform(body_rgb, cloth), od / "Textures" / f"{pre}_body_color_uniform.jpg")
    save_rgb(body_rgb, od / "Textures" / f"{pre}_body_color.jpg")
    save_mask(cloth, od / "Textures" / f"{pre}_body_mask.png")

    for part in ("head", "body"):
        n = t / f"{pre}_{part}_normal.tga"
        if n.exists():
            save_rgb(load(n), od / "Textures" / f"{pre}_{part}_normal.jpg", q=92)

    op = t / f"{pre}_opacity_color.tga"
    if op.exists():
        opa = load(op)
        a = opa[..., 3]
        op_med = float(np.median(lum(opa)[a > 0.5])) if (a > 0.5).any() else 0.15
        ones = np.ones(a.shape, np.float32)
        rgb = darken_hair(opa, ones, op_med) if recolor and name not in KEEP_HAIR else opa[..., :3]
        save_rgba(np.concatenate([rgb, a[..., None]], -1), od / "Textures" / f"{pre}_opacity_color.png")
        if recolor and name in GRAY_VARIANTS:
            rgb = gray_hair(opa, ones, op_med)
            save_rgba(np.concatenate([rgb, a[..., None]], -1), od / "Textures" / f"{pre}_opacity_color_gray.png")

    if recolor and name in GRAY_VARIANTS:
        hg = gray_hair(np.concatenate([head_rgb, head[..., 3:]], -1), hair, hair_med)
        save_rgb(hg, od / "Textures" / f"{pre}_head_color_gray.jpg")

    if preview is not None:
        tiles = [head[..., :3], head_rgb, np.repeat(hair[..., None], 3, -1), body[..., :3], body_rgb, np.repeat(cloth[..., None], 3, -1)]
        row = np.concatenate([np.asarray(Image.fromarray((np.clip(x, 0, 1) * 255).astype(np.uint8)).resize((256, 256))) for x in tiles], 1)
        Image.fromarray(row).save(preview / f"{name}.png")
    print(name, "skin", np.round(ref, 3), "hair_med", round(hair_med, 3))


def copy_animations(src_root: Path, out_root: Path):
    found = {}
    for p in sorted((src_root / "Assets/Animations").glob("*/*.max.fbx")):
        name = p.name[: -len(".max.fbx")]
        folder = p.parent.name.rsplit("_", 1)[-1]
        if name in found and CATALOG_ANIMS.get(name) != folder:
            continue
        found[name] = p
    ad = out_root / "Animations"
    ad.mkdir(parents=True, exist_ok=True)
    for name, p in found.items():
        shutil.copy2(p, ad / f"{name}.fbx")
    missing = [n for n in CATALOG_ANIMS if n not in found]
    print(f"animations: {len(found)} copied" + (f"; not fetched (catalog slots stay empty): {', '.join(missing)}" if missing else ""))


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("src", type=Path, help="folder written by fetch.py (contains Assets/ and LICENSE.md)")
    ap.add_argument("out", type=Path, help="Rocketbox root inside the Unity project, e.g. Assets/Rocketbox")
    ap.add_argument("avatars", nargs="*", help="only these avatars (default: all found)")
    ap.add_argument("--preview", type=Path, help="write before/after/mask strips here")
    ap.add_argument("--example-recolor", action="store_true", help="apply the optional example recolor (see above)")
    args = ap.parse_args()
    src, out = args.src.expanduser(), args.out.expanduser()
    if args.preview:
        args.preview.mkdir(parents=True, exist_ok=True)
    found = find_avatars(src)
    unknown = [a for a in args.avatars if a not in found]
    if unknown:
        sys.exit(f"not found in {src}: {', '.join(unknown)} (found: {', '.join(found) or 'none'})")
    if not found:
        sys.exit(f"no avatars in {src}/Assets/Avatars")
    for name in (args.avatars or found):
        process(name, found[name], out, args.preview, args.example_recolor)
    if not args.avatars:
        copy_animations(src, out)
        shutil.copy2(src / "LICENSE.md", out / "LICENSE.md")


if __name__ == "__main__":
    main()
