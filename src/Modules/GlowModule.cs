using System.Drawing;
using System.Linq;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using Antibait.Models;

namespace Antibait.Modules;

public static class GlowModule
{
    // Slots en attente de création d'entité (évite les doublons de timer)
    private static readonly HashSet<int> _pendingSlots = new();

    // True uniquement après EventRoundFreezeEnd (= après les scans extra-1..extra-4 de
    // breakerandopendoor). Créer des CDynamicProp avant ce point provoque le crash
    // "WriteEnterPVS: GetEntServerClass failed" (EF_IN_STAGING_LIST pendant le scan).
    private static bool _safeToCreate = false;

    // ── CheckTransmit ────────────────────────────────────────────────────────

    public static void OnPlayerTransmit(CCheckTransmitInfo info, CCSPlayerController viewer)
    {
        if (!Util.IsPlayerValid(viewer)) return;

        foreach (var (target, data) in Globals.GlowData.ToList())
        {
            if (!Util.IsPlayerEntityValid(target) || !data.GlowEnt.IsValid || !data.ModelRelay.IsValid)
            {
                RemoveGlow(target);
                continue;
            }

            // Le joueur ne se voit pas lui-même, et les morts n'ont pas de glow actif
            if (target.Slot == viewer.Slot || !target.PawnIsAlive)
            {
                info.TransmitEntities.Remove(data.ModelRelay);
                info.TransmitEntities.Remove(data.GlowEnt);
                continue;
            }

            // Tout le monde voit le glow (sauf la cible elle-même)
            info.TransmitEntities.Add(data.ModelRelay);
            info.TransmitEntities.Add(data.GlowEnt);
        }
    }

    // ── Event handlers ───────────────────────────────────────────────────────

    public static HookResult OnRoundStart(EventRoundStart @event, GameEventInfo info)
    {
        Globals.LastAliveHighlighted = 0;
        _safeToCreate = false;  // sera mis à true dans OnRoundFreezeEnd
        return HookResult.Continue;
    }

    public static HookResult OnRoundFreezeEnd(EventRoundFreezeEnd @event, GameEventInfo info)
    {
        // FreezeEnd fire APRÈS tous les scans extra-N de breakerandopendoor : création sûre
        _safeToCreate = true;

        Globals.Plugin.AddTimer(0.3f, () =>
        {
            if (!_safeToCreate) return;
            foreach (var player in Util.GetValidPlayers().Where(p => p.PawnIsAlive))
                ScheduleGlow(player);
        });

        return HookResult.Continue;
    }

    public static HookResult OnRoundEnd(EventRoundEnd @event, GameEventInfo info)
    {
        _safeToCreate = false;
        _pendingSlots.Clear();

        foreach (var player in Globals.GlowData.Keys.ToList())
            RemoveGlow(player);

        Globals.LastAliveHighlighted = 0;

        return HookResult.Continue;
    }

    public static HookResult OnPlayerSpawn(EventPlayerSpawn @event, GameEventInfo info)
    {
        var player = @event.Userid;
        if (!Util.IsPlayerEntityValid(player)) return HookResult.Continue;

        // Spawn en cours de round (respawn retake) : on peut créer les entités
        if (_safeToCreate)
            ScheduleGlow(player);

        return HookResult.Continue;
    }

    public static HookResult OnPlayerDeath(EventPlayerDeath @event, GameEventInfo info)
    {
        var player = @event.Userid;
        if (player == null) return HookResult.Continue;

        _pendingSlots.Remove(player.Slot);
        RemoveGlow(player);

        if (Globals.LastAliveWatched.Count > 0)
            Globals.Plugin.AddTimer(0.1f, CheckLastAlive);

        return HookResult.Continue;
    }

    public static HookResult OnPlayerDisconnect(EventPlayerDisconnect @event, GameEventInfo info)
    {
        var player = @event.Userid;
        if (player == null) return HookResult.Continue;

        _pendingSlots.Remove(player.Slot);
        RemoveGlow(player);
        Globals.PermanentGlowPlayers.Remove(player.SteamID);
        Globals.LastAliveWatched.Remove(player.SteamID);

        if (Globals.LastAliveWatched.Count > 0)
            Globals.Plugin.AddTimer(0.1f, CheckLastAlive);

        return HookResult.Continue;
    }

    // ── Logique dernier CT vivant ─────────────────────────────────────────────

    // Vérifie si un joueur de LastAliveWatched est l'unique CT encore en vie.
    // Si oui, il est surbrillancé. Si non, le surbrillancé actuel est retiré.
    public static void CheckLastAlive()
    {
        if (Globals.LastAliveWatched.Count == 0)
        {
            ClearLastAliveHighlight();
            return;
        }

        var aliveCt = Util.GetValidPlayers()
            .Where(p => !p.IsBot && p.Team == CsTeam.CounterTerrorist && p.PawnIsAlive)
            .ToList();

        // Pas exactement 1 CT vivant → pas de surbrillance
        if (aliveCt.Count != 1)
        {
            ClearLastAliveHighlight();
            return;
        }

        var last = aliveCt[0];

        // Le dernier CT vivant n'est pas dans la liste de surveillance
        if (!Globals.LastAliveWatched.Contains(last.SteamID))
        {
            ClearLastAliveHighlight();
            return;
        }

        // Déjà en surbrillance
        if (Globals.LastAliveHighlighted == last.SteamID) return;

        ClearLastAliveHighlight();
        Globals.LastAliveHighlighted = last.SteamID;

        if (!Globals.PermanentGlowPlayers.Contains(last.SteamID) && _safeToCreate)
            ScheduleGlow(last);
    }

    private static void ClearLastAliveHighlight()
    {
        ulong prevId = Globals.LastAliveHighlighted;
        if (prevId == 0) return;

        Globals.LastAliveHighlighted = 0;

        if (Globals.PermanentGlowPlayers.Contains(prevId)) return;

        var prev = Util.GetValidPlayers().FirstOrDefault(p => p.SteamID == prevId);
        if (prev != null)
            RemoveGlow(prev);
    }

    // ── Création / suppression des entités glow ─────────────────────────────

    public static void ScheduleGlow(CCSPlayerController player)
    {
        if (!NeedsGlow(player, out _)) return;

        RemoveGlow(player);

        if (!_pendingSlots.Add(player.Slot)) return;

        Globals.Plugin.AddTimer(0.5f, () =>
        {
            _pendingSlots.Remove(player.Slot);

            if (!_safeToCreate) return;
            if (!Util.IsPlayerValid(player) || !player.PawnIsAlive) return;

            RemoveGlow(player);
            CreateGlow(player);
        });
    }

    private static void CreateGlow(CCSPlayerController player)
    {
        if (Globals.GlowData.ContainsKey(player)) return;

        var pawn = player.PlayerPawn?.Value;
        if (pawn == null || !pawn.IsValid || !player.PawnIsAlive) return;

        string? model = Util.GetPlayerModel(player);
        if (string.IsNullOrWhiteSpace(model) || !model.EndsWith(".vmdl", StringComparison.OrdinalIgnoreCase))
            return;

        var modelRelay = Utilities.CreateEntityByName<CDynamicProp>("prop_dynamic");
        if (modelRelay == null) return;

        var glowEntity = Utilities.CreateEntityByName<CDynamicProp>("prop_dynamic");
        if (glowEntity == null)
        {
            modelRelay.DispatchSpawn();
            modelRelay.Remove();
            return;
        }

        // Spawnflags=256 avant DispatchSpawn (non-réseau uniquement)
        modelRelay.Spawnflags = 256;
        glowEntity.Spawnflags = 256;

        modelRelay.SetModel(model);
        glowEntity.SetModel(model);

        modelRelay.DispatchSpawn();
        glowEntity.DispatchSpawn();

        Globals.GlowData[player] = new GlowData { GlowEnt = glowEntity, ModelRelay = modelRelay };

        // Propriétés réseau appliquées dans la frame suivante (entités hors liste de staging)
        Server.NextFrame(() =>
        {
            if (!Globals.GlowData.ContainsKey(player) || !modelRelay.IsValid || !glowEntity.IsValid)
            {
                RemoveGlow(player);
                return;
            }
            if (!Util.IsPlayerValid(player) || !player.PawnIsAlive)
            {
                RemoveGlow(player);
                return;
            }
            var livePawn = player.PlayerPawn?.Value;
            if (livePawn == null || !livePawn.IsValid)
            {
                RemoveGlow(player);
                return;
            }

            if (!NeedsGlow(player, out var color))
            {
                RemoveGlow(player);
                return;
            }

            modelRelay.Render     = Color.Transparent;
            modelRelay.RenderMode = RenderMode_t.kRenderNone;
            glowEntity.Render     = Color.FromArgb(1, 0, 0, 0);

            glowEntity.Glow.GlowRange         = 0;    // portée illimitée
            glowEntity.Glow.GlowRangeMin      = 0;
            glowEntity.Glow.GlowColorOverride  = color;
            glowEntity.Glow.GlowTeam           = -1;  // visible par toutes les équipes
            glowEntity.Glow.GlowType           = 3;   // à travers les murs et les smokes

            modelRelay.AcceptInput("FollowEntity", livePawn,    modelRelay, "!activator");
            glowEntity.AcceptInput("FollowEntity", modelRelay,  glowEntity, "!activator");
        });
    }

    public static void RemoveGlow(CCSPlayerController player)
    {
        if (!Globals.GlowData.TryGetValue(player, out var data)) return;

        if (data.GlowEnt.IsValid)    data.GlowEnt.Remove();
        if (data.ModelRelay.IsValid) data.ModelRelay.Remove();

        Globals.GlowData.Remove(player);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    // Détermine si le joueur doit être en surbrillance et quelle couleur lui appliquer
    public static bool NeedsGlow(CCSPlayerController player, out Color color)
    {
        color = Color.Transparent;

        if (Globals.PermanentGlowPlayers.Contains(player.SteamID))
        {
            var c = Globals.Config;
            color = Color.FromArgb(255, c.PermanentR, c.PermanentG, c.PermanentB);
            return true;
        }

        if (Globals.LastAliveHighlighted == player.SteamID)
        {
            var c = Globals.Config;
            color = Color.FromArgb(255, c.LastAliveT_R, c.LastAliveT_G, c.LastAliveT_B);
            return true;
        }

        return false;
    }

    // ── Setup / Cleanup ──────────────────────────────────────────────────────

    public static void Setup()
    {
        Globals.Plugin.RegisterEventHandler<EventRoundStart>(OnRoundStart);
        Globals.Plugin.RegisterEventHandler<EventRoundFreezeEnd>(OnRoundFreezeEnd);
        Globals.Plugin.RegisterEventHandler<EventRoundEnd>(OnRoundEnd);
        Globals.Plugin.RegisterEventHandler<EventPlayerDeath>(OnPlayerDeath);
        Globals.Plugin.RegisterEventHandler<EventPlayerDisconnect>(OnPlayerDisconnect);
        Globals.Plugin.RegisterEventHandler<EventPlayerSpawn>(OnPlayerSpawn, HookMode.Post);

        // Hot-reload : un round est déjà en cours et les scans sont passés
        Globals.Plugin.AddTimer(0.5f, () =>
        {
            _safeToCreate = true;
            foreach (var player in Util.GetValidPlayers().Where(p => p.PawnIsAlive))
                ScheduleGlow(player);
        });
    }

    public static void Cleanup()
    {
        _safeToCreate = false;
        _pendingSlots.Clear();

        foreach (var data in Globals.GlowData.Values)
        {
            if (data.GlowEnt.IsValid)    data.GlowEnt.Remove();
            if (data.ModelRelay.IsValid) data.ModelRelay.Remove();
        }

        Globals.GlowData.Clear();
    }
}
