using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Commands;
using Antibait.Modules;

namespace Antibait.Commands;

public static class CommandGlowLast
{
    public static void OnCommand(CCSPlayerController? caller, CommandInfo command)
    {
        if (!CheckPermission(caller)) return;

        string query = command.ArgString.Trim();
        if (string.IsNullOrWhiteSpace(query))
        {
            Util.PrintToChat(caller, "antibait.usage.last");
            return;
        }

        if (!Util.TryResolveSinglePlayer(query, out var target, out var error, out var detail))
        {
            Util.PrintToChat(caller, error, detail);
            return;
        }

        ToggleLastAlive(caller, target);
    }

    public static void ToggleLastAlive(CCSPlayerController? admin, CCSPlayerController target)
    {
        string adminName = admin?.PlayerName ?? "Console";

        if (Globals.LastAliveWatched.Remove(target.SteamID))
        {
            // Si ce joueur était actuellement en surbrillance "dernier CT", on retire le glow
            if (Globals.LastAliveHighlighted == target.SteamID)
            {
                Globals.LastAliveHighlighted = 0;
                if (!Globals.PermanentGlowPlayers.Contains(target.SteamID))
                    GlowModule.RemoveGlow(target);
            }

            Util.PrintToChat(admin,   "antibait.last.off", target.PlayerName);
            Util.PrintToChat(target,  "antibait.last.target.off", adminName);
        }
        else
        {
            Globals.LastAliveWatched.Add(target.SteamID);
            Util.PrintToChat(admin,   "antibait.last.on", target.PlayerName);
            Util.PrintToChat(target,  "antibait.last.target.on", adminName);

            // Appliquer immédiatement si ce joueur est déjà le seul CT vivant
            GlowModule.CheckLastAlive();
        }
    }

    private static bool CheckPermission(CCSPlayerController? caller)
    {
        if (caller == null) return true;
        if (!AdminManager.PlayerHasPermissions(caller, Globals.Config.AdminPermission))
        {
            Util.PrintToChat(caller, "antibait.noperm");
            return false;
        }
        return true;
    }
}
