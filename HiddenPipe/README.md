# Hidden Pipe 1.0.0 · 隐藏铁管

从 Steam 启动《无限机兵》，用剧情角色前往「厄瑞涅的战争熔炉」大厅的兑换商店。在「武器」或「全部」中选择 **~ ？？？？~** 并确认购买。英文名称为 **~ ? ? ? ? ~**。这件商品不要求先兑换「定军」或「凝刻天光」，也不消耗碎晶、种子或首领核心。

这是本篇可用的基础武器，沿用游戏内置的模型、图标、动作、技能与属性。商品仅在大厅兑换商店出现，试炼途中不添加。每次打开商店时，插件检查角色背包及个人仓库。已经持有任一阶段时显示售罄，全部卖掉后重新进店可以再领。

## 安装和移除

- 需要 Windows x64 版游戏、对应 DLC 和 BepInEx 6 Unity IL2CPP。本机已用 Steam Proton 和 BepInEx 6.0.0-be.788 测试。
- 退出游戏后，把安装包中的 BepInEx 文件夹合并到 AI-LIMIT.exe 所在目录。只需一份 BepInEx/plugins/HiddenPipe/HiddenPipe.dll，进化终点印记可以同时保留。
- 如需移除，退出游戏，把 HiddenPipe 文件夹移出 plugins。此举只移除商店入口。插件没有删除背包物品或回滚存档的功能。
- 游戏更新后如商品未出现，可在 BepInEx/LogOutput.log 搜索 Hidden Pipe。若武器或商店编号不再匹配，插件会跳过添加，避免发放错误物品。

## 开发

HiddenPipe.cs 中的 Offer 在 ShopManager.GetShop 返回后执行。它只向 ShopItemsDic 加入一条临时商品，不向存档中的 ShopData.ItemList 添加商品。游戏负责分类、购买确认和武器发放。零价商品的 Price、PriceItemID 和 PriceItemCount 均为 0。若要改成材料兑换，需要同时提供有效的材料种类、编号和正数数量。

| 项目 | 本机游戏数据 |
| --- | --- |
| 商店和临时商品 | 2099 和 20991166 |
| 武器系列和技能 | 999 和 999 |
| 基础武器及后续阶段 | 1166 → 1167 → 1168 → 1169 |
| 名称文本编号 | 1101133 |
| 资源名 | Sword_SuperWaterPipe |
| 基础物理攻击配置值 | 122 |

如要更换武器，同步修改 WeaponId、LastStage、CheckConfig 中的资源和系列校验、商品编号与日志文本。当前 HasPipe 利用了这四个编号连续的特点，其他武器需按实际编号检查。

在本机项目目录执行下列命令。需要支持 net6.0 的 .NET SDK 和首次启动后生成的 BepInEx/interop。项目默认从相邻的 Steam 游戏目录读取依赖。

```sh
dotnet build HiddenPipe.csproj -c Release
```

在其他位置编译时指定游戏目录。

```sh
dotnet build HiddenPipe.csproj -c Release -p:GameDir="/实际路径/steamapps/common/AI Limit"
```

编译完成后，退出游戏，将 bin/Release/net6.0/HiddenPipe.dll 替换到 BepInEx/plugins/HiddenPipe/。请勿把整个源码目录放进 plugins，以免加载多份 DLL。

## 验证范围

随附的 test.log 记录了本机游戏进程中的临时测试。使用空白内存角色调用原生商店接口，检查商品分类、价格、材料要求和售罄状态。调用 BuyItem 时截取了物品发放和扣款请求，再单独使用游戏的 AddWeapon 方法检查临时背包中的武器与技能。测试工具已移除。未用正式角色点击购买、存盘读回或实战测试。
