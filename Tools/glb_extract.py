"""GLB 요약 + 텍스처를 역할별 이름으로 추출한다 (Higgsfield/Tripo GLB → Unity 가져오기용).

    python Tools/glb_extract.py <model.glb> [출력 접두어]

예) python Tools/glb_extract.py Assets/Art/Models/Sushi/SalmonNeta_Aburi.glb Assets/Art/Textures/Sushi/T_SalmonNeta_Aburi
 → T_SalmonNeta_Aburi_Color.jpg / _MetalRough.jpg / _Normal.png (원본 형식 그대로)

이미지 순서가 역할 순서와 같다는 보장이 없으므로, 머티리얼 → textures[].source로 역할을 찾는다.
Unity 가져오기 설정: Color = sRGB, MetalRough·Normal = 선형 '일반(Default)' 텍스처
(glTFast 셰이더는 노멀맵을 Unity NormalMap 형식으로 읽지 않는다). 최대 크기 1024, 압축.
"""
import json, struct, sys

path = sys.argv[1]
prefix = sys.argv[2] if len(sys.argv) > 2 else None
data = open(path, 'rb').read()
_, _, length = struct.unpack_from('<III', data, 0)
off, js, binc = 12, None, None
while off < length:
    clen, ctype = struct.unpack_from('<II', data, off)
    chunk = data[off + 8: off + 8 + clen]
    if ctype == 0x4E4F534A: js = json.loads(chunk)
    elif ctype == 0x004E4942: binc = chunk
    off += 8 + clen

for m in js.get('meshes', []):
    for p in m['primitives']:
        idx = js['accessors'][p['indices']]
        pos = js['accessors'][p['attributes']['POSITION']]
        print('mesh', m.get('name'), 'tris', idx['count'] // 3, 'verts', pos['count'],
              'size', [round(b - a, 3) for a, b in zip(pos['min'], pos['max'])],
              'tangents', 'TANGENT' in p['attributes'])

roles = {}
for mat in js.get('materials', []):
    pbr = mat.get('pbrMetallicRoughness', {})
    print('material', mat.get('name'), 'metallic', pbr.get('metallicFactor', 1), 'roughness', pbr.get('roughnessFactor', 1))
    if 'baseColorTexture' in pbr: roles.setdefault('Color', pbr['baseColorTexture']['index'])
    if 'metallicRoughnessTexture' in pbr: roles.setdefault('MetalRough', pbr['metallicRoughnessTexture']['index'])
    if 'normalTexture' in mat: roles.setdefault('Normal', mat['normalTexture']['index'])
    if 'occlusionTexture' in mat: roles.setdefault('Occlusion', mat['occlusionTexture']['index'])

for role, tex_index in roles.items():
    img = js['images'][js['textures'][tex_index]['source']]
    bv = js['bufferViews'][img['bufferView']]
    raw = binc[bv.get('byteOffset', 0): bv.get('byteOffset', 0) + bv['byteLength']]
    ext = '.png' if img.get('mimeType') == 'image/png' else '.jpg'
    print('texture', role, img.get('mimeType'), len(raw), 'bytes')
    if prefix:
        out = f"{prefix}_{role}{ext}"
        open(out, 'wb').write(raw)
        print('  ->', out)
