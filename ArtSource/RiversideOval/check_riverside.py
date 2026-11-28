"""Compare the editable source and FBX with the offline sampler. This is not the Unity preflight."""
from pathlib import Path
import json
import sys

import bpy

folder, tools = map(Path, sys.argv[sys.argv.index("--")+1:])
sys.path.insert(0, str(tools))
from layout_blender import mesh_group, overlay, replay

data = json.loads((folder/"offline-probes.json").read_text(encoding="utf-8"))
samples = data["samples"]
overlay(samples, "Riverside Oval offline probes", folder/"Riverside measurements.svg")

def winding():
    faces=0
    for obj in bpy.context.scene.objects:
        if obj.type!="MESH" or mesh_group(obj.name) not in ("race","apron","pit","start-finish","restart-start","restart-end"):
            continue
        obj.data.calc_loop_triangles()
        vertices=[obj.matrix_world @ v.co for v in obj.data.vertices]
        for triangle in obj.data.loop_triangles:
            a,b,c=map(vertices.__getitem__,triangle.vertices)
            assert (b-a).cross(c-a).z>1e-9,(obj.name,triangle.index)
            faces+=1
    return faces

bpy.ops.wm.open_mainfile(filepath=str(folder/"RiversideOval.blend"),load_ui=False,use_scripts=False)
authored,_ = replay(samples,"Editable source")
authored["upwardTriangles"]=winding()
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(folder/"RiversideOval.fbx"),use_image_search=False)
exported,_ = replay(samples,"Reimported FBX")
exported["upwardTriangles"]=winding()
(folder/"geometry-verification.json").write_text(json.dumps(dict(probeCount=len(samples),
  authored=authored,exported=exported)),encoding="utf-8")
for label,result in (("Blender",authored),("FBX",exported)):
    print(label,len(samples),result["upwardTriangles"],result["maxOffsetMeters"])
