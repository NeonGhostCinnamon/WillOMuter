using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game.ClientState.Objects.SubKinds;
using FFXIVClientStructs.FFXIV.Client.Game.Character;

namespace WillOMuter;

// What other plugins (Will-o-Lantern's player menu) can ask of the lists. Names start with the plugin's own,
// so the test build answers separately.
public sealed unsafe partial class Individual
{
    private readonly List<Action> ipcGone = new();

    public void RegisterIpc(Dalamud.Plugin.IDalamudPluginInterface plugins, string prefix)
    {
        void Ask<T1, TOut>(string name, Func<T1, TOut> answer)
        {
            var gate = plugins.GetIpcProvider<T1, TOut>($"{prefix}.{name}");
            gate.RegisterFunc(answer);
            ipcGone.Add(gate.UnregisterFunc);
        }

        void Tell<T1, T2, TOut>(string name, Func<T1, T2, TOut> answer)
        {
            var gate = plugins.GetIpcProvider<T1, T2, TOut>($"{prefix}.{name}");
            gate.RegisterFunc(answer);
            ipcGone.Add(gate.UnregisterFunc);
        }

        var version = plugins.GetIpcProvider<int>($"{prefix}.ApiVersion");
        version.RegisterFunc(() => 1);
        ipcGone.Add(version.UnregisterFunc);

        // Off means nothing on any list is muted, so whoever asks can say so.
        var on = plugins.GetIpcProvider<bool>($"{prefix}.IsSwitchedOn");
        on.RegisterFunc(() => config.AllEnabled);
        ipcGone.Add(on.UnregisterFunc);

        // People, by name and home world.
        var isMuted = plugins.GetIpcProvider<string, uint, bool>($"{prefix}.IsPersonMuted");
        isMuted.RegisterFunc((name, world) => config.IndividualEnabled && Find(name, world) is { Enabled: true });
        ipcGone.Add(isMuted.UnregisterFunc);

        var setMuted = plugins.GetIpcProvider<string, uint, bool, bool>($"{prefix}.SetPersonMuted");
        setMuted.RegisterFunc((name, world, on) =>
        {
            if (Player(name, world) is not { } player)
                return false;
            if (on)
            {
                Add(player.Name, player.WorldId, player.WorldName);
                // Muted for real, whatever the list's switch or an older entry of theirs says.
                config.IndividualEnabled = true;
                if (Find(player.Name, player.WorldId) is { } entry)
                {
                    entry.Enabled = true;
                    if (!entry.MuteVoices && !entry.MuteFootsteps && !entry.MuteSkills && !entry.MuteCrafting)
                        entry.MuteVoices = entry.MuteFootsteps = entry.MuteSkills = true;
                }

                save();
                Refresh();
            }
            else if (Find(player.Name, player.WorldId) is { } listed)
            {
                Remove(listed);
            }

            return true;
        });
        ipcGone.Add(setMuted.UnregisterFunc);

        // Minions, asked about by their owner's object id.
        Ask<ulong, bool>("IsMinionMuted", owner => OwnersMinion(owner) is var id && id != 0 && config.MutedMinions.Contains(id));
        Tell<ulong, bool, bool>("SetMinionMuted", (owner, on) =>
        {
            var id = OwnersMinion(owner);
            if (id == 0)
                return false;
            if (on)
            {
                config.MutedMinions.Add(id);
                config.MinionsEnabled = true;
                config.MinionsAll = false;
            }
            else
            {
                config.MutedMinions.Remove(id);
            }

            save();
            Refresh();
            return true;
        });

        // Emotes, by their row in the game's Emote sheet.
        Ask<uint, bool>("IsEmoteMuted", emote => config.EmotesEnabled && config.MutedEmotes.Contains(emote));
        Tell<uint, bool, bool>("SetEmoteMuted", (emote, on) =>
        {
            if (emote == 0)
                return false;
            if (on)
            {
                config.MutedEmotes.Add(emote);
                config.EmotesEnabled = true;
            }
            else
            {
                config.MutedEmotes.Remove(emote);
            }

            save();
            Refresh();
            return true;
        });
    }

    private uint OwnersMinion(ulong owner)
        => objects.FirstOrDefault(o => o.GameObjectId == owner) is IPlayerCharacter pc && pc.Address != IntPtr.Zero
            ? MinionKey((Character*)pc.Address)
            : 0u;

    public void UnregisterIpc()
    {
        foreach (var gone in ipcGone)
            gone();
        ipcGone.Clear();
    }
}
