using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Commands;
using Antibait.Modules;

namespace Antibait.Commands;

public static class CommandGlow
{
    public static void OnCommand(CCSPlayerController? caller, CommandInfo command)
    {
        if (!CheckPermission(caller)) return;

        string query = command.ArgString.Trim();
        if (string.IsNullOrWhiteSpace(query))
        {
            Util.PrintToChat(caller, "antibait.usage.glow");
            return;
        }

        if (!Util.TryResolveSinglePlayer(query, out var target, out var error, out var detail))
        {
            Util.PrintToChat(caller, error, detail);
            return;
        }

        ToggleGlow(caller, target);
    }

    public static void ToggleGlow(CCSPlayerController? admin, CCSPlayerController target)
    {
        string adminName = admin?.PlayerName ?? "Console";

        if (Globals.PermanentGlowPlayers.Remove(target.SteamID))
        {
            // Retirer le glow sauf si ce joueur est encore surbrillancé comme dernier CT vivant
            if (Globals.LastAliveHighlighted != target.SteamID)
                GlowModule.RemoveGlow(target);

            Util.PrintToChat(admin, "antibait.glow.off", target.PlayerName);
            Util.PrintToChat(target, "antibait.glow.target.off", adminName);
        }
        else
        {
            Globals.PermanentGlowPlayers.Add(target.SteamID);
            GlowModule.ScheduleGlow(target);
            Util.PrintToChat(admin, "antibait.glow.on", target.PlayerName);
            Util.PrintToChat(target, "antibait.glow.target.on", adminName);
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
