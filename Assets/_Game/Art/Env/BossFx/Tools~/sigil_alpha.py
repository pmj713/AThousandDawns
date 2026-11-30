# 주술 족장 마법진 (Resources/GoblinChiefFx/Sigil.png): VARCO 이미지(sigil_source.txt, 바탕이 이미 투명)를 게임용으로 맞춰요.
#   대마법진은 이 그림을 가운데에서 네 칸으로 잘라 쓰니 (InkBossPatternFx.Chief), 그림의 원 중심을 찾아 정사각형 가운데로 옮기고
#   바깥 가시 끝이 테두리에 닿게 크기를 맞춰요. 원 밖(반지름 1 너머)은 지워요. 색은 그대로, 선이 조금 더 또렷하게 불투명도를 올려요.
# 사용: blender -b --factory-startup --python sigil_alpha.py -- <varco.png> <out.png>
import bpy, sys, numpy as np

a = sys.argv[sys.argv.index("--") + 1:]
im = bpy.data.images.load(a[0]); W, H = im.size
px = np.array(im.pixels[:]).reshape(H, W, 4)
alpha = px[..., 3]
ys, xs = np.nonzero(alpha > 0.5)
cy, cx = ys.mean(), xs.mean()                       # 네 겹 대칭이라 불투명한 픽셀의 무게 중심 = 원 중심
rad = np.percentile(np.sqrt((ys - cy) ** 2 + (xs - cx) ** 2), 99.9)
print("SIGIL centre", round(cx, 1), round(cy, 1), "radius", round(rad, 1))
N = 1024
yy, xx = (np.mgrid[0:N, 0:N] + 0.5) / N * 2 - 1
sx = np.clip(np.round(cx + xx * rad * 1.02).astype(int), 0, W - 1)
sy = np.clip(np.round(cy + yy * rad * 1.02).astype(int), 0, H - 1)
out = px[sy, sx].copy()
out[..., 3] = np.clip(out[..., 3] * 1.15, 0, 1) * np.clip((1.0 - np.sqrt(xx ** 2 + yy ** 2)) / 0.01, 0, 1)
o = bpy.data.images.new("s", N, N, alpha=True); o.pixels = out.ravel()
o.filepath_raw = a[1]; o.file_format = 'PNG'; o.save(); print("SIGIL ok")
