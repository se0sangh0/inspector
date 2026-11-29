"""Read image pixels without changing them and write a JSON bounds report."""
from pathlib import Path
import json
from PIL import Image

BASE = Path(__file__).resolve().parent
manifest = json.loads((BASE / "preview/manifest.json").read_text())
reference = manifest["reference"]

def bbox(data, index):
    with Image.open((BASE / "preview" / data["sheet"]).resolve()) as source:
        image = source.copy()
    w, h = data["cell"]
    x, y = index % data["cols"] * w, index // data["cols"] * h
    alpha = image.getchannel("A").crop((x, y, x+w, y+h))
    return alpha.point(lambda value: 255 if value > 128 else 0).getbbox()

records = []
for action in manifest["animations"]:
    for index in range(action["frameCount"]):
        use_idle = action["alignment"].get("useIdleBookends") and index in (0, action["frameCount"]-1)
        source = reference if use_idle else action
        source_index = 0 if use_idle else index
        box = bbox(source, source_index)
        a = source["alignment"]
        px, py = a["anchors"][source_index]
        tx, ty = a["target"]
        scale = a["scale"]
        local = [(box[0]-px)*scale, (box[1]-py)*scale, (box[2]-px)*scale, (box[3]-py)*scale]
        stage = [tx+local[0], ty+local[1], tx+local[2], ty+local[3]]
        for visual_scale in (1.25, 1.5, 1.75):
            world_scale = manifest["comparison"]["pixelsPerUnit"] / manifest["comparison"]["boss"]["pixelsPerUnit"] * visual_scale
            origin_y = 840 - (reference["cell"][1]-reference["alignment"]["anchors"][0][1]) * reference["alignment"]["scale"] * world_scale
            for flip in (False, True):
                lo, hi = (-local[2], -local[0]) if flip else (local[0], local[2])
                rect = [1050+lo*world_scale, origin_y+local[1]*world_scale, 1050+hi*world_scale, origin_y+local[3]*world_scale]
                contained = stage[0] >= 0 and stage[1] >= 0 and stage[2] <= 640 and stage[3] <= 640 and rect[0] >= 0 and rect[1] >= 0 and rect[2] <= 1600 and rect[3] <= 1000
                records.append({"motion":action["id"],"frame":index+1,"bossScale":visual_scale,"flipped":flip,"source":"idle_0" if use_idle else "action","stageBBox":[round(v,2) for v in stage],"comparisonBBox":[round(v,2) for v in rect],"contained":contained})
result = {"basis":"Foreground alpha > 128; source images and renderer metadata, not Unity validation.","passed":sum(r["contained"] for r in records),"failed":sum(not r["contained"] for r in records),"records":records}
(BASE / "alignment-validation.json").write_text(json.dumps(result,ensure_ascii=False,indent=2))
print(json.dumps({k:v for k,v in result.items() if k!="records"},ensure_ascii=False))
raise SystemExit(0 if not result["failed"] else 1)
