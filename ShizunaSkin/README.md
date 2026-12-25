# 静名·蕾姆·御折木 1.0.2

供本机《无限机兵》使用。人物由用户提供的 PMX 转换，文件内署名为 Falcom《黎之轨迹》，提取、改造为秋叶零与花泽躁。未使用太刀、刀鞘或关联贴图。

从 Steam 进入游戏，默认启用。操控角色时按 F8 在原版和静名外观间切换。开关保存在游戏目录的 BepInEx/config/local.ailimit.shizuna.cfg。需要关闭时也可以在退出游戏后把 Enabled 改为 false。

- 只对本地玩家的模型生效，不变更装备数值、武器或存档。换肤期间会隐藏原版头、身体、配饰和机械臂的外观。
- 1.0.2 将长发的朝向主要交给上背控制。发根和发带跟随头部，发尾根据腰背的位置限制向内摆动，减轻俯身抬头时外套穿出头发的现象。
- 裙摆和外套随身体骨骼运动。带自动眨眼。未移植完整 MMD 物理、口型或表情控制。动作幅度较大时仍可能穿模，过场中的独立角色可能保持原貌。
- 模型使用自带贴图和原版角色的 `HDRP/AiToon` 着色器。1.0.1 对头发、服装和身体启用不透明渲染和深度写入，仅对眼睛贴图启用透明裁切，以减少背景描边透过人物的现象。骨骼绑定、动作和武器显示沿用 1.0.0。
- 如需卸载，退出游戏后将 BepInEx/plugins/ShizunaSkin 整个目录移出 plugins。无需改动其他插件。
- 在 BepInEx/LogOutput.log 中查找 Shizuna Skin。进入可操控角色时，Attached to 表示已挂载人物模型。

## 本地验证

1.0.2 使用同一套游戏角色骨骼摆出[站立](Preview/1.0.2/Idle.png)、[前倾](Preview/1.0.2/Lean.png)、[大幅前倾](Preview/1.0.2/DeepLean.png)和[收身](Preview/1.0.2/Tuck.png)四个姿势。每张图左侧是 1.0.1，右侧是 1.0.2。对比图用 Blender 按游戏引擎输出的模型位置重新渲染，光照与游戏内有差异。未在正式存档中复现实际攻击动作。

以原始模型高度低于 1.25 米的发丝三角形为统计范围，与外套相交的三角形对数在普通前倾时从 66 降至 0，大幅前倾时从 651 降至 4。肩颈附近仍可能相交。详见[测量结果](Preview/1.0.2/Intersections.txt)和[游戏测试日志](Preview/1.0.2/HairCheck.log)。

1.0.1 使用游戏内的 ArrisaActor2 骨骼副本做了独立渲染测试。对比[条纹背景](Preview/1.0.1/Occlusion.png)和[纯色背景](Preview/1.0.1/Back.png)，头发中央未见背景横纹。两图中头发中央区域的 RGB 通道平均绝对差约为 0.10，左侧同尺寸背景区域约为 34.76，取值范围为 0 至 255。测试没有载入正式存档，截图中的台阶场景尚未复测。

[正面预览](Preview/1.0.1/Front.png) · [暗光预览](Preview/1.0.1/Dim.png) · [测试日志](Preview/1.0.1/Preview.log)

Preview 根目录保留了 1.0.0 的三张人物图与测试记录，覆盖模型加载、关节变形、外观开关、原衣装恢复和武器显示。

## 工程

使用 .NET 6 SDK 在本目录运行 `dotnet build -c Release`。从 bin/Release/net6.0 取 ShizunaSkin.dll，旁边保留 Model 文件夹。项目读取本机 Steam 的 BepInEx/interop 和 core。

已有转换后的模型，平时无需重新生成。若要重建，在安装 Pillow 和 NumPy 的环境中从项目根目录运行下列命令，使用原始人物文件和同级 texture 文件夹。Tools/rest.json 仅含绑定所需的骨骼坐标和变换。

```sh
python3 Tools/convert.py "$HOME/Downloads/Rem/静名·蕾姆·御折木" Model
```
