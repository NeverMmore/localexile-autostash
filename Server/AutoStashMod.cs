using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using GameServer.Core;
using GameServer.Core.Protocol.Instance;

/// <summary>Sends picked-up currency, fragments and divination cards to the personal stash. Only the units just picked up
/// move: what already lay in the inventory stays there. A pickup and its deposit are separate steps, and the deposit is one
/// save transaction, so an item that cannot be stored simply stays in the inventory.</summary>
public sealed class AutoStashMod : IMod
{
    public sealed record Choices(bool Enabled, List<string> Kinds, bool Overflow, List<string> Keep,
        string Show, string Side, int Height, int IconSize, int Seconds);

    static readonly string[] AllKinds =
    [
        "currency", "shards", "essences", "splinters", "delve", "oils", "catalysts", "delirium", "expedition",
        "scarabs", "fragments", "invitations", "cards",
    ];

    // Special tabs with a slot per item type, then the ordinary grids (quad, premium, normal).
    static readonly byte[] Special =
    [
        StashRules.Currency, StashRules.Fragment, StashRules.Divination, StashRules.Essence, StashRules.Delve,
        StashRules.Blight, StashRules.Delirium, StashRules.Ultimatum,
    ];
    static readonly byte[] Ordinary = [7, 1, 0];

    IModContext mod = null!;
    volatile Choices choices = null!;

    public void Load(IModContext context)
    {
        mod = context;
        choices = mod.Settings<Choices>();
        GameEvents.GroundItemPicked.Add(mod.Manifest.Id, Picked);
        GameEvents.Packet(InstanceRulesets.ActionId).Add(mod.Manifest.Id, (player, message) => Task.FromResult(PickupList.Hello(player, message)));
        GameEvents.Command(mod.Manifest.Id, "autostash",
            "/autostash [on|off|test] | <kind>|overflow on|off | show all|stashed|off | keep|unkeep <item name>", Command);
        mod.Log("picked-up currency, fragments and cards go to the stash; /autostash.");
    }

    /// <summary>The settings page's kind of an item type, or null for what this mod leaves alone.</summary>
    public static string? KindOf(ItemCatalog.BaseType type)
    {
        if (type.Quest is not null) return null;
        string leaf = type.Id[(type.Id.LastIndexOf('/') + 1)..], name = type.Name;
        return type.Class switch
        {
            "DivinationCard" => "cards",
            "DelveSocketableCurrency" or "DelveStackableSocketableCurrency" => "delve",
            "Breachstone" => "fragments",
            "MapFragment" => type.Id.Contains("/Scarabs/", StringComparison.Ordinal) ? "scarabs" : "fragments",
            "MiscMapItem" => name.EndsWith("Breachstone", StringComparison.Ordinal) ? "fragments" : "invitations",
            "StackableCurrency" =>
                type.Id.Contains("/DivinationCards/", StringComparison.Ordinal) ? "cards"
                : type.Id.Contains("/Expedition/", StringComparison.Ordinal) ? "expedition"
                : name.Contains("Splinter", StringComparison.Ordinal) ? "splinters"
                : leaf.StartsWith("CurrencyEssence", StringComparison.Ordinal) || leaf == "CurrencyCorruptMonolith" ? "essences"
                : name.EndsWith(" Fossil", StringComparison.Ordinal) ? "delve"
                : leaf.StartsWith("Mushrune", StringComparison.Ordinal) ? "oils"
                : name.EndsWith(" Catalyst", StringComparison.Ordinal) ? "catalysts"
                : leaf.StartsWith("CurrencyAfflictionOrb", StringComparison.Ordinal) ? "delirium"
                : name.EndsWith(" Shard", StringComparison.Ordinal) ? "shards"
                : "currency",
            _ => null,
        };
    }

    public static bool Wanted(ItemCatalog.BaseType type, Choices c) => c.Enabled && KindOf(type) is { } kind
        && c.Kinds.Contains(kind) && !c.Keep.Contains(type.Name, StringComparer.OrdinalIgnoreCase);

    /// <summary>The tabs to try, in order: the player's affinity tab, the special tabs that hold the item, then (when
    /// allowed) ordinary tabs, those that already have the item first.</summary>
    public static List<int> TabsFor(AccountStash stash, Item item, Func<Item, PlayerInventories.Shape?> shapeOf, bool overflow)
    {
        var tabs = new List<int>();
        if (stash.FindAffinityTab(item, shapeOf) is int affinity) tabs.Add(stash.MapDestination(affinity, item, shapeOf));
        var shown = Enumerable.Range(0, stash.Count).Where(t => stash.IsShownTab(t) && !stash.IsPublic(t)).ToList();
        tabs.AddRange(shown.Where(t => stash.TabType(t) is byte type && Special.Contains(type) && stash.Holds(t, item)));
        if (overflow)
            tabs.AddRange(shown.Where(t => stash.TabType(t) is byte type && Ordinary.Contains(type) && stash.Holds(t, item))
                .OrderBy(t => stash.Inventory(t).Items.Any(i => i.Item.TypeHash == item.TypeHash) ? 0 : 1)
                .ThenBy(t => Array.IndexOf(Ordinary, stash.TabType(t)!.Value)));
        return [.. tabs.Where(t => t >= 0).Distinct()];
    }

    /// <summary>Moves up to <paramref name="quantity"/> units of a stackable type from an inventory row into one tab, in one
    /// transaction. Null when nothing moved.</summary>
    public static (int Moved, ItemMoves.Transfer Transfer)? MoveUnits(AccountStash stash, PlayerInventories items, byte row,
        Item item, int quantity, int tab, Func<Item, PlayerInventories.Shape?> shapeOf)
    {
        var limits = stash.ResolveStackLimits(tab, item, shapeOf);
        if (limits is not { } resolved) return null;
        return Saves.Atomically<(int, ItemMoves.Transfer)?>(() =>
        {
            int amount = Math.Min(Math.Min(quantity, items.Count(row, item.TypeHash)), ushort.MaxValue);
            if (amount <= 0 || stash.TabType(tab) != resolved.TabType) return null;
            if (stash.AddStacked(tab, item with { StackSize = (ushort)amount }, shapeOf, out _, resolved) is not { } stacked) return null;
            int moved = amount - stacked.Left;
            if (moved <= 0) return null;
            // Counted just above under the same lock; a mismatch rolls the whole transaction back.
            var paid = items.Pay(row, item.TypeHash, moved)
                ?? throw new InvalidOperationException($"autostash: row {row} no longer holds {moved} of 0x{item.TypeHash:x8}");
            return (moved, new ItemMoves.Transfer(row, 0, null, tab, stacked.Changed, stacked.Added, paid.Changed, [])
            {
                InventoryGone = paid.Removed,
            });
        });
    }

    async Task Picked(Player player, Item item, int quantity)
    {
        var current = choices;
        if (!mod.Lifetime.IsActive || quantity <= 0 || player.Closed || player.LeavingArea || player.PlayerLife == 0) return;
        if (Game.ItemsFor(player).ByHash(item.TypeHash) is not { } type || type.Class == ItemDrops.GoldClass) return;
        bool wanted = Wanted(type, current);
        int left = quantity;
        // The list is shown even when the deposit fails: the pickup itself has happened.
        try { if (wanted) left = await Deposit(player, item, quantity, current); }
        finally
        {
            if (current.Show == "all" || (current.Show == "stashed" && left < quantity))
                await PickupList.Show(player, type, item, quantity, wanted && left > 0, current);
        }
        if (wanted && left > 0) mod.Log($"{type.Name} x{left}: no stash tab has room, kept in the inventory");
    }

    /// <summary>Puts the units just picked up into the stash; returns how many stayed with the player.</summary>
    static async Task<int> Deposit(Player player, Item item, int quantity, Choices current)
    {
        var stash = Game.PersonalStashOf(player);
        var items = Game.ItemsOf(player);
        var tabs = TabsFor(stash, item, Game.ShapeOf, current.Overflow);
        int left = quantity;

        // With the inventory panel open a click puts the item on the cursor instead of into the inventory.
        if (items.Items(PlayerInventories.Cursor) is [var held] && held.Item.TypeHash == item.TypeHash
            && held.Item.StackSize == quantity)
        {
            foreach (int tab in tabs)
            {
                int last = stash.LastTab;
                var moved = ItemMoves.HeldQuickToStash(stash, items, tab, held.Id, Game.ShapeOf, out _);
                if (moved is null) continue;
                stash.SetLastTab(last);
                await Send(player, items, stash, moved);
                left = moved.LeftInInventory?.Item.StackSize ?? 0;
                if (left == 0) break;
            }
        }
        else if (Game.ShapeOf(item) is { MaxStack: > 1 })
        {
            foreach (byte row in new[] { PlayerInventories.MainInventory, PlayerInventories.ExpandedInventory })
                foreach (int tab in tabs)
                {
                    if (left <= 0) break;
                    if (MoveUnits(stash, items, row, item, left, tab, Game.ShapeOf) is not var (moved, transfer)) continue;
                    left -= moved;
                    await Send(player, items, stash, transfer);
                }
        }
        else
        {
            // One of a kind that does not stack (The Black Barya, a charged orb): the newest one is the one picked up.
            var single = new[] { PlayerInventories.MainInventory, PlayerInventories.ExpandedInventory }
                .SelectMany(r => items.Items(r)).Where(i => i.Item.TypeHash == item.TypeHash).MaxBy(i => i.Id);
            if (single is null) return left;
            foreach (int tab in tabs)
            {
                int last = stash.LastTab;
                var moved = ItemMoves.InventoryToStash(stash, items, tab, single.Id, Game.ShapeOf, out _);
                if (moved is null) continue;
                stash.SetLastTab(last);
                left = 0;
                await Send(player, items, stash, moved);
                break;
            }
        }
        return left;
    }

    // A tab whose contents this connection has not been sent comes whole when the panel asks for it, so only the inventory
    // side is sent then.
    static async Task Send(Player player, PlayerInventories items, AccountStash stash, ItemMoves.Transfer moved)
    {
        bool sent = Game.HasTabSent(player, stash, moved.Tab);
        await Game.SendTransfer(player, items, stash, sent ? moved : moved with { TabChanged = [], TabAdded = [] }, tabFirst: false);
        if (!player.Closed && !player.LeavingArea && player.Connection.PlayerSent)
            await GameEvents.RunInventoryChanged(player, moved.Row);
    }

    async Task Command(Player player, string[] args)
    {
        var c = choices;
        string action = args.Length == 0 ? "" : args[0].ToLowerInvariant();
        string value = args.Length == 2 ? args[1].ToLowerInvariant() : "";
        bool? on = value switch { "on" => true, "off" => false, _ => null };
        string name = string.Join(' ', args.Skip(1)).Trim().Trim('"');
        if (action == "test")
        {
            string[] samples = ["Chaos Orb", "Divine Orb", "Rusted Breach Scarab", "The Doctor"];
            int count = 1;
            foreach (string sample in samples)
                if (Game.ItemsFor(player).All.FirstOrDefault(t => t.Name == sample && t.Supported) is { } t)
                    await PickupList.Show(player, t, ItemCatalog.Create(t), count++, false, c);
            await player.Commands!.Reply(PickupList.Ready(player)
                ? "Auto Stash: sample icons sent to the side of the screen (nothing was added to your items)."
                : "Auto Stash: this client has not reported LECE, so the icon list cannot be shown.");
            return;
        }
        Choices? next = action switch
        {
            "on" => c with { Enabled = true },
            "off" => c with { Enabled = false },
            "overflow" when on is bool b => c with { Overflow = b },
            "show" when value is "all" or "stashed" or "off" => c with { Show = value },
            "keep" when name.Length is > 0 and <= 100 => c with { Keep = [.. c.Keep.Where(k => !k.Equals(name, StringComparison.OrdinalIgnoreCase)), name] },
            "unkeep" when name.Length > 0 => c with { Keep = [.. c.Keep.Where(k => !k.Equals(name, StringComparison.OrdinalIgnoreCase))] },
            _ when on is bool b && AllKinds.Contains(action) => c with { Kinds = [.. AllKinds.Where(k => k == action ? b : c.Kinds.Contains(k))] },
            _ => null,
        };
        if (next is null && action.Length > 0)
        {
            await player.Commands!.Reply("Use /autostash on|off|test; <kind>|overflow on|off; show all|stashed|off; keep|unkeep <item name>. "
                + $"Kinds: {string.Join(", ", AllKinds)}.");
            return;
        }
        if (next is not null) { mod.SaveSettings(next); choices = c = next; }
        static string S(bool v) => v ? "on" : "off";
        var off = AllKinds.Except(c.Kinds).ToList();
        await player.Commands!.Reply($"Auto Stash {S(c.Enabled)}; kinds {(off.Count == 0 ? "all" : $"all but {string.Join(", ", off)}")}; ordinary tabs {S(c.Overflow)}; "
            + $"icon list {c.Show}{(PickupList.Ready(player) ? "" : " (LECE not seen)")}. Kept in the inventory: {(c.Keep.Count == 0 ? "nothing" : string.Join(", ", c.Keep))}.");
    }
}

/// <summary>The messages to autostash.Client.dll, which draws the list. They travel in LECE's host ruleset (0xA0), and only
/// to a client that has shown it runs LECE: a stock client has no such ruleset.</summary>
public static class PickupList
{
    const string Channel = "autostash";
    const uint Magic = 0x4E4D4F44; // "NMOD"
    static readonly ConditionalWeakTable<Player, object> Clients = new();
    static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    static long sequence;
    static (object Key, Dictionary<ushort, string> Paths)? icons;

    public static bool Ready(Player player) => Clients.TryGetValue(player, out _) || LeceHandshake.HasConfirmedHandshake(player);

    /// <summary>C→S 0x02ca: the client half says it is there. Every other message is left to its own handler.</summary>
    public static bool Hello(Player player, byte[] message)
    {
        byte row;
        byte[] frame;
        try { (row, frame) = InstanceRulesets.ReadAction(message); }
        catch (InvalidDataException) { return false; }
        if (row != Client.DefaultRulesetId || ChannelOf(frame) != Channel) return false;
        Clients.AddOrUpdate(player, Channel);
        return true;
    }

    public static async Task Show(Player player, ItemCatalog.BaseType type, Item item, int count, bool full, AutoStashMod.Choices c)
    {
        if (c.Show == "off" || player.Closed || player.LeavingArea || !Ready(player)) return;
        string json = JsonSerializer.Serialize(new
        {
            id = type.Id, icon = IconOf(item.VisualIdentity) ?? IconOf(type.VisualIdentity) ?? "", name = type.Name, count, full,
            side = c.Side, height = c.Height, iconSize = c.IconSize, seconds = c.Seconds,
        }, Json);
        await Client.For(player).SendRuleset(Client.DefaultRulesetId, Encode(Channel, "PickupShown", json, Interlocked.Increment(ref sequence)),
            $"autostash list: {type.Name} x{count}");
    }

    /// <summary>The inventory icon of an ItemVisualIdentity HASH16, the mods' own rows included.</summary>
    public static string? IconOf(ushort visual)
    {
        object key = ClientTables.CacheKey;
        if (icons is not { } cached || !Equals(cached.Key, key))
        {
            var paths = new Dictionary<ushort, string>();
            if (ClientTables.TableOrNull("ItemVisualIdentity") is { } table)
                foreach (var r in table)
                    if (r.TextOrNull("DDSFile") is { Length: > 0 } path) paths.TryAdd((ushort)r.Long("HASH16"), path);
            icons = cached = (key, paths);
        }
        return cached.Paths.GetValueOrDefault(visual);
    }

    // [u32 magic][u16 protocol][u16+utf8 channel][u16+utf8 type][u32+utf8 json][i64 sequence], big-endian (LECE MessageCodec).
    public static byte[] Encode(string channel, string type, string json, long number)
    {
        byte[] c = Encoding.UTF8.GetBytes(channel), t = Encoding.UTF8.GetBytes(type), j = Encoding.UTF8.GetBytes(json);
        byte[] frame = new byte[22 + c.Length + t.Length + j.Length];
        var s = frame.AsSpan();
        BinaryPrimitives.WriteUInt32BigEndian(s, Magic);
        BinaryPrimitives.WriteUInt16BigEndian(s[4..], 1);
        BinaryPrimitives.WriteUInt16BigEndian(s[6..], (ushort)c.Length);
        c.CopyTo(s[8..]);
        s = s[(8 + c.Length)..];
        BinaryPrimitives.WriteUInt16BigEndian(s, (ushort)t.Length);
        t.CopyTo(s[2..]);
        s = s[(2 + t.Length)..];
        BinaryPrimitives.WriteUInt32BigEndian(s, (uint)j.Length);
        j.CopyTo(s[4..]);
        BinaryPrimitives.WriteInt64BigEndian(s[(4 + j.Length)..], number);
        return frame;
    }

    public static string? ChannelOf(ReadOnlySpan<byte> frame)
    {
        if (frame.Length < 8 || BinaryPrimitives.ReadUInt32BigEndian(frame) != Magic) return null;
        int length = BinaryPrimitives.ReadUInt16BigEndian(frame[6..]);
        return frame.Length < 8 + length ? null : Encoding.UTF8.GetString(frame.Slice(8, length));
    }
}
