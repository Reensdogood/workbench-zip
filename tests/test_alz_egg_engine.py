"""End-to-end tests for the packaged Rust engine; fixtures are CC0 upstream samples."""
import json
import pathlib
import shutil
import struct
import subprocess
import tempfile
import zlib

root = pathlib.Path(__file__).resolve().parent.parent
fixture = root / "tests" / "fixtures"
engine = root / "engine" / "target" / "release" / "myzip-engine.exe"

def call(mode, path, password=None, index=None):
    data = json.dumps(dict(mode=mode, path=str(path), password=password, index=index), ensure_ascii=False).encode()
    return subprocess.run([str(engine)], input=data, capture_output=True, check=False)

def verify(path, name, crc, password=None):
    listing = call("list", path, password)
    assert listing.returncode == 0, listing.stderr.decode(errors="replace")
    entries = json.loads(listing.stdout)["entries"]
    index = next(i for i, entry in enumerate(entries) if entry["name"].replace("\\", "/") == name)
    result = call("extract", path, password, index)
    assert result.returncode == 0, result.stderr.decode(errors="replace")
    assert zlib.crc32(result.stdout) == crc, (path, name)
    result = call("test", path, password)
    assert result.returncode == 0, result.stderr.decode(errors="replace")
    if password:
        assert call("extract", path, "wrong-password", index).returncode != 0

with tempfile.TemporaryDirectory(prefix="myzip-engine-test-") as tmp:
    tmp = pathlib.Path(tmp)
    alz = fixture / "alz"
    egg = fixture / "egg"
    verify(alz / "split_store.alz", "part3.bin", 0xd0333732)
    verify(alz / "enc_deflate.alz", "a.txt", 0x7a553a9d, "test1234")
    verify(egg / "split_store.vol1.egg", "part3.bin", 0xd0333732)
    verify(egg / "aes256.egg", "한글파일.txt", 0xf223d6ec, "test1234")
    verify(egg / "solid.egg", "random.bin", 0xb4c1d904)
    verify(egg / "azo.egg", "azo_fix.sys", 0x4a2ab0d2)

    # Build encrypted split samples from upstream encrypted and split fixtures.
    # These volume layouts are also checked with Bandizip during development.
    adir = tmp / "한글-alz"; adir.mkdir()
    raw = (alz / "enc_deflate.alz").read_bytes(); mid = len(raw) // 2
    (adir / "encrypted.alz").write_bytes(raw[:mid] + (alz / "split_store.alz").read_bytes()[-16:])
    (adir / "encrypted.a00").write_bytes((alz / "split_store.a00").read_bytes()[:8] + raw[mid:])
    verify(adir / "encrypted.alz", "a.txt", 0x7a553a9d, "test1234")

    edir = tmp / "한글-egg"; edir.mkdir()
    raw = (egg / "aes256.egg").read_bytes()
    sig = lambda n: struct.pack("<I", n)
    def header(id, prev, nxt):
        return sig(0x41474745) + struct.pack("<HII", 0x100, id, 0) + sig(0x24f5a262) + b"\0" + struct.pack("<HII", 8, prev, nxt) + sig(0x08e28222)
    assert raw[14:18] == sig(0x08e28222)
    body = raw[18:]; mid = len(body) // 2
    (edir / "encrypted.vol1.egg").write_bytes(header(0x13572468, 0, 0x24681357) + body[:mid])
    (edir / "encrypted.vol2.egg").write_bytes(header(0x24681357, 0x13572468, 0) + body[mid:])
    verify(edir / "encrypted.vol1.egg", "한글파일.txt", 0xf223d6ec, "test1234")

    # Do not let incomplete sets report a successful test.
    for source in (adir / "encrypted.alz", edir / "encrypted.vol1.egg"):
        missing = tmp / ("missing-" + source.suffix); missing.mkdir()
        shutil.copy(source, missing / source.name)
        result = call("test", missing / source.name, "test1234")
        assert result.returncode != 0, source
    damaged = tmp / "damaged.egg"
    data = bytearray((egg / "aes256.egg").read_bytes())
    data[len(data) // 2] ^= 0x80
    damaged.write_bytes(data)
    assert call("test", damaged, "test1234").returncode != 0
print("ALZ/EGG split, encrypted, solid, AZO, CRC, wrong-password and missing-volume checks passed")
