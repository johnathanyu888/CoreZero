"""CC0 surfaces (ambientCG) and a CC0 studio sky (Poly Haven) into Assets/external: python ArtSource/fetch_surfaces.py
Editor/SurfaceMaps.cs packs them into the array the hull shader reads; the sky is what hand-held metal reflects."""
import io, os, urllib.request, zipfile
from concurrent.futures import ThreadPoolExecutor

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "external")
# Slot name in SurfaceMaps.cs: ambientCG asset.
SURFACES = dict(PowderCoat="Metal027", BrushedSteel="Metal009", Gunmetal="Metal029", Rubber="Rubber004",
                WallPlating="MetalPlates004", Grate="SheetMetal004", CarbonFibre="Fabric004")
SKY = "https://dl.polyhaven.org/file/ph-assets/HDRIs/hdr/1k/studio_small_08_1k.hdr"


def get(url):
    return urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "asset-fetch/1.0"}), timeout=120).read()


def surface(item):
    slot, asset = item
    with zipfile.ZipFile(io.BytesIO(get(f"https://ambientcg.com/get?file={asset}_1K-JPG.zip"))) as z:
        for name in z.namelist():
            for ours, theirs in (("Albedo", "_Color.jpg"), ("Normal", "_NormalGL.jpg"), ("Roughness", "_Roughness.jpg"), ("Metallic", "_Metalness.jpg"),
                                 ("AO", "_AmbientOcclusion.jpg"), ("Height", "_Displacement.jpg"), ("Opacity", "_Opacity.jpg")):
                if name.endswith(theirs):
                    with open(f"{ROOT}/pbr/{slot}_{ours}.jpg", "wb") as f:
                        f.write(z.read(name))
    return slot


if __name__ == "__main__":
    os.makedirs(f"{ROOT}/pbr", exist_ok=True)
    os.makedirs(f"{ROOT}/hdri", exist_ok=True)
    with ThreadPoolExecutor(4) as pool:
        print(*pool.map(surface, SURFACES.items()))
    with open(f"{ROOT}/hdri/studio_small_08_1k.hdr", "wb") as f:
        f.write(get(SKY))
