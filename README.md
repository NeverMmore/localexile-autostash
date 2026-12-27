# Auto Stash for LocalExile

**English** · [中文](#中文)

A mod for [LocalExile](https://github.com/LocalExile/LocalExile). Currency, shards, essences, splinters, fossils, oils,
scarabs, map fragments, invitations and divination cards go straight to your stash when you pick them up. A small list at the
side of the screen shows what you picked up: icon and count only.

![Pickup list](docs/pickup-list.png)

*Rendered with the mod's own drawing code, not an in-game screenshot.*

## What it does

- Only the units you just picked up move. Whatever already lay in your inventory stays there.
- Tabs are tried in this order: your affinity tab, the special tab with a slot for the item, then (optional) quad, premium
  and normal tabs.
- If no tab has room, the item stays in your inventory and its count in the list turns orange.
- Quest items, gold, equipment, gems and maps are left alone. Scrolls of Wisdom and Portal Scrolls stay in the inventory by
  default; you can edit that list.

## Requirements

- LocalExile **0.10.0-beta**
- For the on-screen list: [LECE](https://github.com/LocalExile/LocalExile-ClientExtender) 1.6.0 or later with the 3.29.3c or
  3.29.3d client. Without it the stashing still works, only the list is missing.

## Install

Use Waypoint's **Browse** panel, or download `autostash-<version>.zip` from Releases and install the unpacked folder through
Waypoint. Restart the game afterwards so the client half loads.

## Settings and commands

All settings are on the mod's page in Waypoint: kinds, ordinary tabs, items to keep, and the list's side, height, icon size
and time. The same from chat:

| Command | Effect |
|---|---|
| `/autostash` | Show the current settings |
| `/autostash on` / `off` | Turn stashing on or off |
| `/autostash test` | Show sample icons (adds no items) |
| `/autostash <kind> on` / `off` | One kind: `currency`, `shards`, `essences`, `splinters`, `delve`, `oils`, `catalysts`, `delirium`, `expedition`, `scarabs`, `fragments`, `invitations`, `cards` |
| `/autostash overflow on` / `off` | Use ordinary tabs as well |
| `/autostash show all` / `stashed` / `off` | What the list shows |
| `/autostash keep <item name>` / `unkeep <item name>` | Always keep an item in the inventory, or stop doing so |

## Pets: stash what Pet Loot collects

[Pet Loot](https://github.com/LocalExile/LocalExile-Mods/tree/main/mods/petloot) does not tell other mods what a pet picked
up, so by default those items stay in your inventory. This repository has a copy of its script with that one change:
[petloot-patch/PetLootMod.cs](petloot-patch/PetLootMod.cs), for Pet Loot **1.4.3**.

1. In Waypoint, install **Pet Loot** and **Auto Stash** and turn both on.
2. Open [PetLootMod.cs](petloot-patch/PetLootMod.cs) and press **Download raw file** (the arrow at the top right of the code).
3. In your LocalExile folder, open `Mods\Binaries\petloot\`. Copy the `PetLootMod.cs` there to a place
   outside this folder (two copies in it break the mod), then replace it with the downloaded one.
4. A running server reloads it within a second; otherwise it loads at the next start. In game, `/mod` should list `petloot`
   without an error.
5. Choose what the pet collects in Pet Loot's settings. By default it takes gold and common currency only. Turn on **All
   stackable currency**, **Stackable divination cards** and **Stackable map fragments** for the rest. A character that already
   has an entry under **Character profiles** uses the switches in that entry instead.

**Undo:** put your copy back, or reinstall Pet Loot in Waypoint.

**Pet Loot updates** replace the file, so repeat step 3 afterwards. If the new version is not 1.4.3, do not copy this file over
it. Change the new `PetLootMod.cs` by hand instead: find

```csharp
            if (pickup is not null)
                await Game.SendPickup(player, drop.Id, pickup);
```

and make it

```csharp
            if (pickup is not null)
            {
                await Game.SendPickup(player, drop.Id, pickup);
                if (pickup.Quantity > 0) await GameEvents.RunGroundItemPicked(player, drop.Item.Item, pickup.Quantity);
            }
```

## Known limits

- **Testing so far:** used in real play on 0.10.0-beta by one player, with items picked up by hand and by a pet.
  Please report anything odd in Issues.

## Build

The server half is a script (`Server/AutoStashMod.cs`) that LocalExile compiles itself. The client half needs the .NET 10 SDK
and a LocalExile folder with LECE:

```powershell
.\build.ps1 -LocalExileDir "C:\path\to\LocalExile"
```

This writes `dist/autostash-<version>.zip`.

## 中文

[LocalExile](https://github.com/LocalExile/LocalExile) 模组：捡到的通货、碎片、精髓、裂片、化石、圣油、圣甲虫、地图碎片、邀请函和命运卡会直接进仓库，
画面旁边用图标和数量显示刚捡了什么。

- 只移动刚捡起的那几个，背包里原有的不动。
- 依次尝试：你设的亲和页、有专用格子的特殊页、普通页（可关）。都放不下就留在背包，列表里的数量变成橙色。
- 任务物品、金币、装备、宝石和地图不处理。知识卷轴和传送卷轴默认留在背包，名单可以改。
- **需要：** LocalExile 0.10.0-beta。画面旁的列表还需要 LECE 1.6.0 以上（客户端 3.29.3c 或 3.29.3d），没有 LECE 时仍会进仓库，只是没有列表。
- **安装：** 在 Waypoint 的 Browse 里安装，或从 Releases 下载 zip，解压后用 Waypoint 安装该文件夹。装完重启游戏。
- **设置：** 在 Waypoint 的模组设置页，也可以用上表的 `/autostash` 命令。`/autostash test` 会显示几个示例图标，不会增加物品。
- **宠物拾取：** 宠物捡的东西默认留在背包，要进仓库请看下面的安装方法。
- **测试情况：** 已由一名玩家在 0.10.0-beta 的真实游戏中使用过，手动拾取和宠物拾取都试过。有问题请提 Issue。

### 宠物捡的东西也进仓库

[Pet Loot](https://github.com/LocalExile/LocalExile-Mods/tree/main/mods/petloot) 不会告诉其他模组宠物捡了什么，所以默认留在背包。本仓库附带一份改好的脚本
[petloot-patch/PetLootMod.cs](petloot-patch/PetLootMod.cs)，适用于 Pet Loot **1.4.3**，只改了这一处。

1. 在 Waypoint 里安装 **Pet Loot** 和 **Auto Stash**，两个都打开。
2. 打开 [PetLootMod.cs](petloot-patch/PetLootMod.cs)，点代码右上角的下载按钮（Download raw file）。
3. 打开 LocalExile 文件夹里的 `Mods\Binaries\petloot\`，先把原来的 `PetLootMod.cs` 备份到别的文件夹（不要留在同一个文件夹里，两份会让模组报错），再用下载的文件覆盖它。
4. 服务器开着的话一秒内自动重新加载，没开就下次启动时生效。游戏里输入 `/mod`，`petloot` 没有报错就是装好了。
5. 在 Pet Loot 的设置里选宠物捡什么。默认只捡金币和常用通货；其他的要打开 **All stackable currency**（所有可堆叠通货）、**Stackable divination cards**（命运卡）、
   **Stackable map fragments**（地图碎片）。如果你的角色已经出现在 **Character profiles** 里，要改的是那一条里的开关。

**还原：** 把备份放回去，或在 Waypoint 里重装 Pet Loot。

**Pet Loot 更新后** 文件会被换回原版，需要重做第 3 步。如果新版本不是 1.4.3，不要用这个文件覆盖，请按上面英文部分的两段代码手动改新的 `PetLootMod.cs`。

## License

[GPL-2.0](LICENSE), the same as LocalExile. `petloot-patch/` is a modified copy of Pet Loot by zj1022 and stays under
[Apache-2.0](petloot-patch/LICENSE). Not affiliated with or endorsed by Grinding Gear Games.
