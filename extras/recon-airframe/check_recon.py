"""Check the RSC1 export. Pass an optional path to a compiled Core DLL."""
from io import BytesIO
from math import isfinite
from pathlib import Path
from struct import calcsize, unpack
from zipfile import ZipFile
import sys

project = Path(__file__).resolve().parents[2] / "project/SamSWAT.FireSupport"
with ZipFile(project / "CopyToOutput/assets/content/vehicles/tsc_recon.tscdata") as archive:
    data = archive.read("recon.bin")
stream = BytesIO(data)

def read(fmt):
    return unpack("<" + fmt, stream.read(calcsize("<" + fmt)))

assert stream.read(4) == b"RSC1"
colors, x, y, z = read("i3f")
assert 1 <= colors <= 16 and abs(x) < .01 and z < -1
for i in range(colors):
    assert all(0 <= v <= 1 for v in read("5f"))

for label in ("body", "prop"):
    count, = read("i")
    assert 0 < count < 65535
    points = [read("6f") for _ in range(count)]
    for p in points:
        assert all(isfinite(v) for v in p)
        assert .98 < sum(v*v for v in p[3:]) < 1.02
    if label == "body":
        assert min(p[0] for p in points) < -8 and max(p[0] for p in points) > 8
        assert max(p[2] for p in points) > 4 and min(p[2] for p in points) < -5
    else:
        assert all(abs(p[2]) < .2 for p in points)
    used = set()
    triangles = 0
    for i in range(colors):
        length, = read("i")
        assert length >= 0 and length % 3 == 0
        indices = read(str(length) + "H")
        used.update(indices)
        triangles += length // 3
        for a, b, c in zip(indices[::3], indices[1::3], indices[2::3]):
            assert len({a,b,c}) == 3
    assert used == set(range(count))
    print(label, count, "vertices", triangles, "triangles")
assert stream.tell() == len(data)
if len(sys.argv) > 1:
    dll = Path(sys.argv[1]).read_bytes()
    assert data not in dll and b"Tylevo.TacticalServicesControl.Recon.bin" not in dll
    print("Verified that recon geometry is separate from Core")
