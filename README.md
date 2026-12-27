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

## Known limits

- **Pet Loot:** items collected by a pet stay in the inventory, because `petloot` (1.4.3 and 1.5.0) does not tell other mods
  about its pickups. One added line in `PetLootMod.cs` fixes that, right after `await Game.SendPickup(player, drop.Id, pickup);`
  (put both lines in braces, as they follow an `if`). An update of Pet Loot removes the change again.

  ```csharp
  if (pickup.Quantity > 0) await GameEvents.RunGroundItemPicked(player, drop.Item.Item, pickup.Quantity);
  ```
- **Testing so far:** checked offline against the 0.10.0-beta server code with a test save. Please report anything odd in
  Issues.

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
- **宠物拾取：** Pet Loot（1.4.3 和 1.5.0）不会把它的拾取告诉其他模组，所以宠物捡的东西留在背包。按上面 Known limits 里的说明加一行即可，Pet Loot 更新后要重新加。
- **测试情况：** 目前只用测试存档对着 0.10.0-beta 的服务器代码离线测过，有问题请提 Issue。

## License

[GPL-2.0](LICENSE), the same as LocalExile. Not affiliated with or endorsed by Grinding Gear Games.
