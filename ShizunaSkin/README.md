# 《无限机兵》本地换肤 1.3.0 · 亚妮艾丝与静名

仅供本机使用。两套人物都由用户提供的 PMX 转换。亚妮艾丝的模型文件署名为罗伊德的防晒霜（绑定）。静名·蕾姆·御折木的文件内署名为 Falcom《黎之轨迹》，提取、改造为秋叶零与花泽躁。未使用太刀、刀鞘或关联贴图。

从 Steam 进入游戏。全新安装默认选择亚妮艾丝，升级时保留上次选择和启用开关。

| 按键 | 操作 |
| --- | --- |
| F8 | 在原版角色与当前选定的皮肤之间切换 |
| F9 | 在亚妮艾丝与静名之间切换，同时启用换肤 |

插件将选择保存在游戏目录的 `BepInEx/config/local.ailimit.shizuna.cfg`。也可以退出游戏后将 `Selected` 改为 `Agnes` 或 `Shizuna`，将 `Enabled` 改为 `false` 可以停用换肤。

- 只对本地玩家的模型生效，不变更装备数值、武器或存档。换肤期间会隐藏原版头、身体、配饰和机械臂的外观。
- 1.2.0 亚妮艾丝模型修订版恢复了原始 `agnes.pmx` 的下颌、下巴、眼距、睁眼幅度和虹膜大小。只在嘴周保留唇缝闭合和轻微的嘴角弧度。静名沿用 1.2.0 的脸型。插件版本不变。
- 两人的虹膜单独使用游戏的 `HDRP/Unlit` 着色器和原始贴图，减少场景光源造成的偏色。光线很暗时眼睛可能显得较亮。
- 亚妮艾丝的伞形裙摆恢复到 PMX 的原始宽度。拖尾向后展开，飘带向外弯曲，保留后裙开衩。抬腿时上层后裙的摆幅比拖尾小。原始 PMX 和贴图均未改动。
- 1.1.1 将亚妮艾丝的身高调整限制在下颌以下，恢复 PMX 的面部比例并调整眼睛和面部的高光。预览镜头改为平视，不改变游戏镜头。
- 1.1.0 的亚妮艾丝保留光环、长发和自动眨眼。为适应游戏视距，加厚并稍微抬高了光环。长裙收窄并抬高了拖尾，前方裙片随左右腿分别抬起，后方裙摆随步幅摆动。
- 1.0.2 将长发的朝向主要交给上背控制。发根和发带跟随头部，发尾根据腰背的位置限制向内摆动，减轻俯身抬头时外套穿出头发的现象。
- 裙摆和外套随身体骨骼运动。带自动眨眼。未移植完整 MMD 物理、口型或表情控制。动作幅度较大时仍可能穿模，过场中的独立角色可能保持原貌。
- 模型使用自带贴图和原版角色的 `HDRP/AiToon` 着色器。1.0.1 对头发、服装和身体启用不透明渲染和深度写入，仅对眼睛贴图启用透明裁切，以减少背景描边透过人物的现象。骨骼绑定、动作和武器显示沿用 1.0.0。
- 如需卸载，退出游戏后将 BepInEx/plugins/ShizunaSkin 整个目录移出 plugins。无需改动其他插件。
- 在 BepInEx/LogOutput.log 中查找 Shizuna Skin。进入可操控角色时，Attached to 表示已挂载人物模型。

## 本地验证

### 1.3.0 亚妮艾丝动态裙摆

换肤时，插件在亚妮艾丝的裙子上临时增加四排共 64 个控制关节。上层保留挺度，下摆按腿部动作、角色速度和骨盆方向弯曲。临近地面时，受压的裙片沿地面向外滑，起身后逐渐回弹。每次用角色下方的局部平面估算接触位置。这个简化模型不处理逐层布料碰撞。

对比图左边为 1.2.0 的宽裙版，右边为 1.3.0。使用游戏内独立角色和原生持剑动画，奔跑时额外模拟每秒 4.2 米的前移。按每秒 60 次采样前滚，站立宽约 1.66 米，翻滚中段约 1.04 米，落地约 1.16 米，起身后恢复原宽。全部 89 个采样点的活动裙片都在测试平面以上。落地时裙内侧仍与靴子和腿部局部相交。未载入玩家存档，也未验证台阶、斜坡和其他翻滚动作。

[站立](Preview/1.3.0/Stand.png) · [奔跑](Preview/1.3.0/Run.png) · [收身](Preview/1.3.0/Tuck.png) · [倒转](Preview/1.3.0/Contact.png) · [落地](Preview/1.3.0/Landing.png) · [起身](Preview/1.3.0/Recover.png) · [恢复](Preview/1.3.0/Settle.png)

[裙摆尺寸](Preview/1.3.0/Geometry.log) · [地面采样](Preview/1.3.0/Floor.csv) · [局部相交](Preview/1.3.0/Contacts.log) · [游戏测试日志](Preview/1.3.0/Verification.log)

### 亚妮艾丝裙摆修订版

在同一镜头下用游戏里的独立角色拍摄。左侧是收窄后的旧版，右侧是当前版本。静止时裙摆最宽处由 0.748 米恢复至 1.664 米。原模型拖尾比鞋底低约 30 厘米，适配后静止时最低处比鞋底高约 3.7 厘米。

[背面俯视](Preview/Agnes-Skirt/Compare.png) · [背面平视](Preview/Agnes-Skirt/Rear.png) · [正面](Preview/Agnes-Skirt/Front.png) · [侧后方](Preview/Agnes-Skirt/Side.png) · [抬腿](Preview/Agnes-Skirt/Stride.png)

站立、前倾和抬腿时，裙子与飘带、头发和手臂均未检测到相交。后两种姿势仍有腰臀附近布料与身体、飘带与头发局部相交。未在玩家存档中测试翻滚或上下台阶。角色切换、恢复原版和武器显示均通过独立测试。详见[测量结果](Preview/Agnes-Skirt/Geometry.log)和[游戏测试日志](Preview/Agnes-Skirt/Verification.log)。

### 亚妮艾丝面部修订版

使用游戏内独立角色，在相同镜头和灯光下分别渲染了原始 PMX 面部、上一版和当前版本。右侧都是当前版本。原始面部使用 PMX 的顶点和贴图坐标，着色方式与游戏内皮肤相同。没有载入玩家存档。

| 左侧参照 | 正面 | 转头 32° |
| --- | --- | --- |
| 原始 PMX 面部 | [正面](Preview/Agnes-Original/Reference.png) | [侧面](Preview/Agnes-Original/ReferenceSide.png) |
| 上一版 1.2.0 | [正面](Preview/Agnes-Original/Compare.png) | [侧面](Preview/Agnes-Original/CompareSide.png) |

游戏引擎输出的静止姿势中，除嘴周外的 2,236 个面部和眼部顶点与按比例换算后的原始模型最大相差 0.000166 毫米。嘴周保留的修正最大约 1.40 毫米。实测眨眼位移与 1.1.1 的原始眨眼一致。头发、服装、贴图和静名的文件与上一版一致。

[单人预览](Preview/Agnes-Original/Portrait.png) · [闭眼](Preview/Agnes-Original/Blink.png) · [位置核对](Preview/Agnes-Original/Geometry.log) · [游戏测试日志](Preview/Agnes-Original/Verification.log)

### 历史版本

下列旧版对比图左侧是 1.1.1，右侧是修订前的 1.2.0。使用独立角色进行了常规光照、暖光、眨眼和抬腿测试，未进入用户存档场景。实战中的光照和动作可能与预览有所不同。

[静名脸型](Preview/1.2.0/ShizunaFace.png) · [亚妮艾丝脸型](Preview/1.2.0/AgnesFace.png) · [静名暖光](Preview/1.2.0/ShizunaWarm.png) · [亚妮艾丝暖光](Preview/1.2.0/AgnesWarm.png)

[长裙正面](Preview/1.2.0/AgnesFront.png) · [长裙背面](Preview/1.2.0/AgnesBack.png) · [抬腿测试](Preview/1.2.0/AgnesStride.png) · [测试日志](Preview/1.2.0/Verification.log)

1.1.1 已将引擎输出的静止姿势与同尺度的原始 PMX 对照，脸部、唇部和双眼顶点位置的最大差异小于 0.001 毫米。已复测眨眼、两套皮肤互换、关闭换肤和武器显示。新旧版对比图左侧是 1.1.0，右侧是 1.1.1，均在独立角色上使用相同镜头拍摄。

[正面对比](Preview/1.1.1/Compare.png) · [侧面对比](Preview/1.1.1/CompareSide.png) · [全身](Preview/1.1.1/Front.png) · [眨眼](Preview/1.1.1/Blink.png) · [测试日志](Preview/1.1.1/qa.log)

1.1.0 在本机游戏内用独立角色副本测试了启用、原版恢复、静名与亚妮艾丝互换、角色隐藏和武器显示。亚妮艾丝有 33,793 个顶点、58 个关节、6 个材质和 5 张贴图。已检查站立、眨眼、前倾和抬腿姿势。未进正式存档实战或测试过场。

[正面](Preview/1.1.0/Front.png) · [背面](Preview/1.1.0/Back.png) · [面部](Preview/1.1.0/Face.png) · [暗光](Preview/1.1.0/Dim.png) · [条纹背景](Preview/1.1.0/Occlusion.png) · [测试日志](Preview/1.1.0/Verification.log)

1.0.2 使用同一套游戏角色骨骼摆出[站立](Preview/1.0.2/Idle.png)、[前倾](Preview/1.0.2/Lean.png)、[大幅前倾](Preview/1.0.2/DeepLean.png)和[收身](Preview/1.0.2/Tuck.png)四个姿势。每张图左侧是 1.0.1，右侧是 1.0.2。对比图用 Blender 按游戏引擎输出的模型位置重新渲染，光照与游戏内有差异。未在正式存档中复现实际攻击动作。

以原始模型高度低于 1.25 米的发丝三角形为统计范围，与外套相交的三角形对数在普通前倾时从 66 降至 0，大幅前倾时从 651 降至 4。肩颈附近仍可能相交。详见[测量结果](Preview/1.0.2/Intersections.txt)和[游戏测试日志](Preview/1.0.2/HairCheck.log)。

1.0.1 使用游戏内的 ArrisaActor2 骨骼副本做了独立渲染测试。对比[条纹背景](Preview/1.0.1/Occlusion.png)和[纯色背景](Preview/1.0.1/Back.png)，头发中央未见背景横纹。两图中头发中央区域的 RGB 通道平均绝对差约为 0.10，左侧同尺寸背景区域约为 34.76，取值范围为 0 至 255。测试没有载入正式存档，截图中的台阶场景尚未复测。

[正面预览](Preview/1.0.1/Front.png) · [暗光预览](Preview/1.0.1/Dim.png) · [测试日志](Preview/1.0.1/Preview.log)

Preview 根目录保留了 1.0.0 的三张人物图与测试记录，覆盖模型加载、关节变形、外观开关、原衣装恢复和武器显示。

## 工程

使用 .NET 6 SDK 在本目录运行 `dotnet build -c Release`。从 bin/Release/net6.0 取 ShizunaSkin.dll，旁边保留静名的 Model 文件夹和亚妮艾丝的 Agnes 文件夹。项目读取本机 Steam 的 BepInEx/interop 和 core。

已有转换后的模型，平时无需重新生成。若要重建，在安装 Pillow 和 NumPy 的环境中从项目根目录运行相应命令，保留原始人物文件与各自的贴图目录。Tools/rest.json 仅含绑定所需的骨骼坐标和变换。

```sh
python3 Tools/agnes.py "$HOME/Downloads/agnes" Agnes
python3 Tools/convert.py "$HOME/Downloads/Rem/静名·蕾姆·御折木" Model
```
