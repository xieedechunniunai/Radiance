"""Restore GG_Radiance's serialized AudioSource references from Hollow Knight 1.5.78.11833.

Optional maintenance tool for a Unity 6 re-export. Tested with UnityPy 1.25.4.
Writes a separate bundle. It never updates the installed game or a running mod.
"""
from argparse import ArgumentParser
from pathlib import Path
from struct import Struct, pack_into, unpack_from

import UnityPy
from UnityPy.streams import EndianBinaryReader


# 一代的 AudioSource 所在文件及 PathID。只处理明确挂有默认音频的预制体。
# 最后一项与通用 Audio Player Actor 同名，但不含 PlayAudioAndRecycle。
SOURCES = (
    ("Block Hit v2", "resources.assets", 13847, "sword_hit_reject"),
    ("Block Hit", "resources.assets", 13868, "sword_hit_reject"),
    ("Radiant Orb", "sharedassets407.assets", 179, "magic_projectile_move_loop"),
    ("Mage Orb", "sharedassets34.assets", 725, "magic_projectile_move_loop"),
    ("Death Explode Boss", "sharedassets32.assets", 613, "boss_explode"),
    ("Stun Effect", "resources.assets", 13852, "boss_stun"),
    ("Audio Essence_flash", "resources.assets", 13865, "dream_essence_corpse_collect"),
    ("Dream Mage Lord Phase2", "sharedassets407.assets", 180, "mage_lord_run_loop"),
    ("Audio Player Actor", "sharedassets425.assets", 87, "gg_transition_out"),
)
ROW = Struct("<qqIi")


def require(ok, message):
    if not ok:
        raise ValueError(message)


def original_clips(game_dir):
    files, clips = {}, {}

    def file(name):
        if name not in files:
            env = UnityPy.load(str(game_dir / name))
            files[name] = next(iter(env.files.values()))
        return files[name]

    for owner, filename, source_id, expected in SOURCES:
        src = file(filename)
        source = src.objects[source_id]
        require(source.type.name == "AudioSource", f"Wrong game version for {owner}")
        go = source.read().m_GameObject.deref()
        require(go.peek_name() == owner, f"Wrong source object for {owner}")
        ptr = source.read_typetree()["m_audioClip"]
        bank = file(src.externals[ptr["m_FileID"] - 1].path) if ptr["m_FileID"] else src
        obj = bank.objects[ptr["m_PathID"]]
        require(obj.type.name == "AudioClip" and obj.peek_name() == expected, f"Wrong clip for {owner}")
        clip = obj.read_typetree()
        resource = clip["m_Resource"]
        with (game_dir / resource["m_Source"]).open("rb") as stream:
            stream.seek(resource["m_Offset"])
            blob = stream.read(resource["m_Size"])
        require(blob.startswith(b"FSB5") and len(blob) == resource["m_Size"], expected)
        if expected in clips:
            require(clips[expected][1] == blob, f"Inconsistent shared clip {expected}")
        clips[expected] = clip, blob
    return clips


def source_map(shared):
    # 限定到共享预制体。场景中的 Boss Control 和通用一次性播放器由 FSM 传入音效。
    targets = {s[0] for s in SOURCES}
    result = {}
    for src in shared.objects.values():
        if src.type.name != "AudioSource":
            continue
        go = src.read().m_GameObject.deref()
        name = go.peek_name()
        if name not in targets:
            continue
        if name == "Audio Player Actor":
            if any(c.component.deref().type.name == "MonoBehaviour" for c in go.read().m_Component):
                continue
            require(src.read_typetree()["MinDistance"] > 200, "Unexpected transition audio player")
        require(name not in result, f"Ambiguous prefab {name}")
        result[name] = src
    require(result.keys() == targets, f"Missing prefabs {targets - result.keys()}")
    return result


def serialize_shared(shared, replacements, added):
    # Unity 6 的 v22 对象表。保留原有对象偏移、类型树、脚本和内嵌纹理的字节布局。
    # 新对象排在末尾，旧对象的 PathID 及其引用均不变。
    h = shared.header
    require(h.version == 22 and h.endian == "<", "Unsupported serialized file layout")
    raw = bytearray(shared.reader.bytes)
    table = b"".join(ROW.pack(o.path_id, o.byte_start - h.data_offset, o.byte_size, o.type_id)
                     for o in shared.objects.values())
    start = raw.find(table, 48, h.data_offset)
    count = len(shared.objects)
    require(start >= 56, "Missing object table")
    # 数量字段可未对齐，第一条记录按 4 字节对齐。
    positions = [p for p in range(start - 7, start - 3)
                 if unpack_from("<I", raw, p)[0] == count and not any(raw[p + 4:start])]
    require(len(positions) == 1, "Unexpected object table")
    count_pos = positions[0]
    for path_id, blob in replacements.items():
        obj = shared.objects[path_id]
        require(len(blob) == obj.byte_size, f"Size changed for {path_id}")
        raw[obj.byte_start:obj.byte_start + obj.byte_size] = blob

    extra = bytearray()
    for path_id, type_id, blob in added:
        raw.extend(bytes(-len(raw) % 8))
        extra.extend(ROW.pack(path_id, len(raw) - h.data_offset, len(blob), type_id))
        raw.extend(blob)
    if not extra:
        return raw
    # 保留原有数据区的对齐。元数据长度不计入对齐填充。
    growth = (len(extra) + 15) & ~15
    pack_into("<I", raw, count_pos, count + len(added))
    pack_into(">IQQ", raw, 20, h.metadata_size + len(extra), len(raw) + growth, h.data_offset + growth)
    raw[h.data_offset:h.data_offset] = bytes(growth - len(extra))
    raw[start + len(table):start + len(table)] = extra
    return raw


def restore(bundle_path, game_dir, output):
    require(not output.exists(), "Choose a new output path")
    originals = original_clips(game_dir)
    env = UnityPy.load(str(bundle_path))
    bundle = next(iter(env.files.values()))
    shared_name, = [n for n in bundle.files if n.endswith(".sharedAssets")]
    resource_name, = [n for n in bundle.files if n.endswith(".resource")]
    shared = bundle.files[shared_name]
    audio = bytearray(bundle.files[resource_name].bytes)
    sources = source_map(shared)
    existing = {o.peek_name(): o for o in shared.objects.values() if o.type.name == "AudioClip"}
    template = existing["sword_hit_reject"]
    ids, patches, added = {}, {}, []
    for name, (original, blob) in originals.items():
        current = existing.get(name)
        obj = current or template
        tree = obj.read_typetree()
        stream = tree["m_Resource"]
        require(stream["m_Source"].endswith("/" + resource_name), f"Wrong bank for {name}")
        start = stream["m_Offset"]
        if current and audio[start:start + stream["m_Size"]] == blob:
            ids[name] = current.path_id
            continue
        # 直接搬运 1578 的原始音频数据，不重新编码。保留 Unity 6 的空间设置和归档路径。
        for key in ("m_Name", "m_Channels", "m_Frequency", "m_BitsPerSample", "m_Length",
                    "m_SubsoundIndex", "m_CompressionFormat", "m_LoadType", "m_PreloadAudioData",
                    "m_LoadInBackground", "m_IsTrackerFormat", "m_Ambisonic"):
            tree[key] = original[key]
        audio.extend(bytes(-len(audio) % 32))
        stream.update(m_Offset=len(audio), m_Size=len(blob))
        audio.extend(blob)
        serialized = obj.save_typetree(tree)
        if current:
            patches[current.path_id] = serialized
            ids[name] = current.path_id
        else:
            new_id = max(shared.objects) + 1 + len(added)
            ids[name] = new_id
            added.append((new_id, template.type_id, serialized))

    for name, _, _, clip in SOURCES:
        obj = sources[name]
        tree = obj.read_typetree()
        # Unity 6 用 m_Resource 引用 AudioClip，m_audioClip 只是旧版迁移字段。
        require(tree["m_audioClip"]["m_PathID"] == 0, "Unexpected legacy clip")
        ptr = tree["m_Resource"]
        require(ptr["m_FileID"] == 0 and ptr["m_PathID"] in (0, ids[clip]), f"Existing binding on {name}")
        if not ptr["m_PathID"]:
            ptr["m_PathID"] = ids[clip]
            patches[obj.path_id] = obj.save_typetree(tree)
        print(f"{name} -> {clip} (PathID {ids[clip]})")
    if not patches and not added:
        print("No changes required.")
        return
    modified = serialize_shared(shared, patches, added)
    for name, file in list(bundle.files.items()):
        if name == shared_name:
            payload = bytes(modified)
        elif name == resource_name:
            payload = bytes(audio)
        else:
            payload = file.reader.bytes
        reader = EndianBinaryReader(payload)
        reader.flags = file.flags
        bundle.files[name] = reader
    print(f"Packing {len(added)} new clips and {len(patches)} updated objects...", flush=True)
    packed = bundle.save(packer="original")
    with output.open("xb") as stream:
        stream.write(packed)


if __name__ == "__main__":
    parser = ArgumentParser(description=__doc__)
    parser.add_argument("bundle", type=Path)
    parser.add_argument("hollow_knight_data", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    restore(args.bundle, args.hollow_knight_data, args.output)
