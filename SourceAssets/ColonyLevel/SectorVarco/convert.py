"""Import the sector VARCO props (one item per call or all ready items) into the game.

blender -b --factory-startup --python convert.py -- [ID ...]
1. Copies raw service output  %TEMP%/as-level-5030cd/sector-varco/raw/<ID>/{result.glb, reference.png, provenance*}
   into SourceAssets/ColonyLevel/SectorVarco/raw/<ID>/ (signed URLs removed) and snapshots the sector manifests.
2. Welds coincident coordinates before reduction and renders the source/game meshes from two angles with PBR and clay.
3. Stages FBX, 1K textures and measured topology in the inbox final-candidates/<ID>/.
4. After visual review: ... convert.py -- --approve ID [ID ...]
   copies the measured triangles/length into accepted.json {"items":[{id, asset, triangles, length, approved}]}.
Approved assets keep their existing Unity paths and .meta. Full original files are retained.
"""
import json
import os
import re
import shutil
import hashlib
import subprocess
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent / "VarcoDaily"))
sys.dont_write_bytecode = True
import convert as daily  # noqa: E402  (VarcoDaily converter)

INBOX = Path(os.environ.get("SECTOR_VARCO_INBOX", Path(os.environ["LOCALAPPDATA"]) / "Temp/as-level-5030cd/sector-varco"))
RAW = HERE / "raw"
REVIEW = HERE / "review"
ACCEPTED = HERE / "accepted.json"  # approved game FBX only (reviewed)
QC = HERE / "qc.json"  # every conversion, measured
UNITY_OUT = Path(os.environ.get("SECTOR_VARCO_UNITY_OUT", daily.PROJECT / "Unity/After_Seconds_Build_V0.01/Assets/Afrer_Seconds/05.Model/Props/SectorVarco"))
SIGNED = re.compile(r"https?://[^\s\"']*[?&](X-Amz-|Signature=|Expires=|sig=|token=)[^\s\"']*", re.I)


def manifests():
    """id -> manifest item from every <sector>.json in the inbox (snapshotted beside this script)."""
    items = {}
    keep = HERE / "manifests"
    keep.mkdir(exist_ok=True)
    for sector in ("habitat","research","staff","security","logistics","factory"):
        path = INBOX / (sector+".json")
        if not path.is_file(): path=keep/(sector+".json")
        if path.stem.endswith("-structure") or path.stem == "run-journal":
            continue
        data = json.loads(path.read_text("utf-8-sig"))
        if "items" not in data:
            continue
        if path.resolve() != (keep/path.name).resolve(): shutil.copy2(path, keep / path.name)
        for item in data["items"]:
            items[item["id"]] = dict(item, sector=data.get("sector", path.stem))
    return items


def preserve(item_id):
    src, dst = INBOX / "raw" / item_id, RAW / item_id
    if not (src / "result.glb").exists():
        if (dst / "result.glb").exists():
            return dst
        raise FileNotFoundError(src / "result.glb")
    dst.mkdir(parents=True, exist_ok=True)
    for f in src.iterdir():
        if f.is_file() and (f.suffix.lower() in {".glb", ".png", ".jpg", ".json", ".txt"}):
            if f.suffix.lower() in {".json", ".txt"}:
                (dst / f.name).write_text(SIGNED.sub("<signed-url-removed>", f.read_text("utf-8-sig", errors="replace")), encoding="utf-8")
            else:
                shutil.copy2(f, dst / f.name)
    return dst


TUNING = HERE / "tuning.json"  # per-item overrides found in review: {"ID": {"budget": [max, target], "preWeld": true}}


def tuning(item_id):
    return json.loads(TUNING.read_text("utf-8")).get(item_id, {}) if TUNING.exists() else {}


def stage_for(item_id):
    return INBOX / "final-candidates" / item_id


def apply_surface_finishes(item, assets, model):
    import bpy
    import numpy as np
    if item not in ("LedgerCradle","SlideViewer","LoadingDockRampPlate"):
        return
    stage=stage_for(item)
    albedo=assets/(item+"_Albedo.png")
    original=stage/"initial-atlas.png"
    shutil.copy2(albedo,original)
    py=os.environ.get("SECTOR_PYTHON",str(Path.home()/".cache/codex-runtimes/codex-primary-runtime/dependencies/python/python.exe"))
    if item == "LoadingDockRampPlate":
        subprocess.run([py,str(HERE/"ramp_finish.py"),str(original),str(albedo)],check=True)
    else:
        geom=model.data;geom.calc_loop_triangles()
        xyz=np.array([[tuple(model.matrix_world@geom.vertices[i].co) for i in tri.vertices] for tri in geom.loop_triangles])
        low,high=xyz.min(axis=(0,1)),xyz.max(axis=(0,1))
        uv=np.array([[tuple(geom.uv_layers.active.data[i].uv) for i in tri.loops] for tri in geom.loop_triangles])
        nfile=stage/"game-mesh.npz"
        np.savez(nfile,xyz=((xyz-low)/(high-low)).astype("f4"),uv=uv.astype("f4"),bounds=np.array([low,high]))
        subprocess.run([py,str(HERE/"research_finish.py"),"paint",item,str(nfile),str(original),str(stage/"paint")],check=True)
        shutil.copy2(stage/"paint"/albedo.name,albedo)
    bsdf=next(n for n in model.data.materials[0].node_tree.nodes if n.type=="BSDF_PRINCIPLED")
    node=bsdf.inputs["Base Color"].links[0].from_node
    node.image=bpy.data.images.load(str(albedo),check_existing=False)


def run(item_id,spec):
    sys.path.insert(0,str(HERE))
    import sector_reduction
    raw=preserve(item_id)
    folder=stage_for(item_id); folder.mkdir(parents=True,exist_ok=True)
    target=int(os.environ.get("SECTOR_TRI_TARGET",sector_reduction.BUDGETS[item_id]))
    return sector_reduction.build(item_id,spec,raw,folder,folder/"review",daily,target,apply_surface_finishes)


def atomic_json(path, payload):
    tmp=path.with_suffix(".writing~")
    tmp.write_text(json.dumps(payload,indent=2),encoding="utf8");tmp.replace(path)


def promote(item_id, spec, trial=None):
    folder=Path(trial) if trial else stage_for(item_id)
    if not (folder/"proof.json").exists(): raise FileNotFoundError(folder/"proof.json")
    proof=json.loads((folder/"proof.json").read_text(encoding="utf-8-sig"))
    assets=folder/"assets"; length=float(spec["length"])
    if "dimensionsMetres" not in proof and "lengthMetres" not in proof:
        raw=proof["rawTopology"];low=proof["gameTopology"];dims=dict(zip(["length","depth","height"],proof["dimensions"]))
        proof=dict(id=item_id,sector=spec["sector"],purpose=spec["purpose"],rooms=spec["rooms"],support=spec["support"],
            lengthMetres=length,sourceTriangles=raw["triangles"],triangles=low["triangles"],budget=int(proof["target"])+1,
            dimensions=dims,uv=True,rawTopology=raw,gameTopology=low,textures=proof["textures"],yawDegrees=proof["yaw"],
            fbx="Props/SectorVarco/"+item_id+".fbx",raw="SourceAssets/ColonyLevel/SectorVarco/raw/"+item_id,review="SourceAssets/ColonyLevel/SectorVarco/review/"+item_id)
    low=proof["gameTopology"];raw=proof["rawTopology"]
    assert proof["id"]==item_id and abs(proof["dimensions"]["length"]-length)<.005
    assert 600<=proof["triangles"]<=proof["budget"] and low["finiteUV"] and low["slotCount"]==1
    assert low["boundaryEdges"]<=raw["boundaryEdges"]+2 and low["overConnectedEdges"]<=raw["overConnectedEdges"]+2
    files=sorted(p for p in assets.glob(item_id+"*") if p.is_file() and p.suffix in (".fbx",".png"))
    if {q.name for q in files}.issuperset({item_id+".fbx",item_id+"_Albedo.png",item_id+"_Normal.png"}) is False:
        raise ValueError("Required FBX or PBR map missing for "+item_id)
    preserve(item_id); dest=REVIEW/item_id;dest.mkdir(parents=True,exist_ok=True)
    if (folder/"review").is_dir():
        shutil.copytree(folder/"review",dest,dirs_exist_ok=True)
    else:
        for img in folder.glob("*.jpg"):
            (dest/"after").mkdir(exist_ok=True);shutil.copyfile(img,dest/"after"/img.name)
        for img in (INBOX/"qa"/item_id).glob("review-*.png"):
            (dest/"before").mkdir(exist_ok=True);shutil.copyfile(img,dest/"before"/img.name)
    for label in ("before","after"):
        close=folder/(label+"-close.jpg")
        if close.is_file():shutil.copyfile(close,dest/(label+"-close.jpg"))
    UNITY_OUT.mkdir(parents=True,exist_ok=True)
    for src in files:
        target=UNITY_OUT/src.name
        if not target.exists() or hashlib.sha256(target.read_bytes()).digest()!=hashlib.sha256(src.read_bytes()).digest():
            tmp=target.with_suffix(target.suffix+".writing~");shutil.copyfile(src,tmp);tmp.replace(target)
    proof["reviewed"]=True;proof["files"]=[f.name for f in files]
    proof["assetSha256"]={f.name:hashlib.sha256(f.read_bytes()).hexdigest() for f in files}
    after=dest/"after"
    summary=dict(id=item_id,source="raw/"+item_id+"/result.glb",sourceTriangles=proof["sourceTriangles"],
        triangles=proof["triangles"],dimensionsMetres=proof["dimensions"],yawAppliedDegrees=proof["yawDegrees"],
        pivot="bottom centre",textures=proof["textures"],fbx=item_id+".fbx",
        views=sorted(p.name for p in after.glob("*.jpg")),approved=True)
    atomic_json(after/(item_id+".json"),summary)
    qc=json.loads(QC.read_text("utf-8-sig")) if QC.exists() else {}
    qc[item_id]=proof;atomic_json(QC,qc)
    approved=json.loads(ACCEPTED.read_text("utf-8-sig")) if ACCEPTED.exists() else {"items":[]}
    rows={r["id"]:r for r in approved["items"]};rows[item_id]=dict(id=item_id,asset="Assets/Afrer_Seconds/05.Model/Props/SectorVarco/"+item_id+".fbx",triangles=proof["triangles"],length=round(length,4),approved=True)
    atomic_json(ACCEPTED,{"items":sorted(rows.values(),key=lambda r:r["id"])})
    print("SECTOR_APPROVED",item_id,proof["triangles"],flush=True)


if __name__=="__main__":
    args=sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else []
    specs=manifests()
    if args and args[0]=="--approve":
        for name in args[1:]: promote(name,specs[name])
    elif args and args[0]=="--adopt":
        promote(args[1],specs[args[1]],args[2])
    else:
        failures=[]
        for name in args or list(specs):
            try:
                row=run(name,specs[name])
                print("SECTOR_STAGED",name,row["triangles"],flush=True)
            except Exception:
                import traceback
                traceback.print_exc();failures.append(name)
        if failures: raise RuntimeError("Unfinished candidates: "+", ".join(failures))
