using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WindowsFirewallHelper;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Makes sure players can reach a server through Windows Firewall (Settings → "Create firewall rules automatically").
    /// - One allow rule per server for its ArkAscendedServer.exe, for Private, Public and Domain networks
    ///   (it used to be only the network type active at the time, so Public could stay blocked).
    /// - Turns off Windows' own block rules for that exe (made when the "Allow access?" pop-up is dismissed), since a
    ///   block rule wins over any allow rule.
    /// - When a server's install folder changes, its rule follows; rules for an exe that's gone are cleaned up.
    /// </summary>
    internal static class ServerFirewall
    {
        private static readonly object gate = new object();

        /// <summary>Checks and fixes the rules for this server. Safe to call on every start.</summary>
        public static void Ensure(ASCTServerConfig server)
        {
            if (!ASCTGlobalConfig.Instance.AutomaticallyCreateFirewallRule) return;

            lock (gate)
            {
                try
                {
                    string exe = server.EXEPath;
                    var rules = ReadRules();
                    FirewallPlan.Result plan = FirewallPlan.Plan(rules, exe, File.Exists);

                    foreach (FirewallRuleInfo block in plan.TurnOff)
                    {
                        try
                        {
                            ((IFirewallRule)block.Rule!).IsEnable = false;
                            ActivityLog.Write(server.Name, $"Turned off the Windows Firewall rule \"{block.Name}\", which blocked players from this server ({FirewallPlan.Describe(block.Profiles)} networks). Windows adds these when its \"Allow access?\" pop-up is closed.");
                        }
                        catch (Exception ex)
                        {
                            ActivityLog.Write(server.Name, $"WARNING: A Windows Firewall rule (\"{block.Name}\") blocks this server and couldn't be turned off ({ex.Message}). Turn it off in Windows Defender Firewall → Advanced settings → Inbound Rules.");
                        }
                    }

                    foreach (FirewallRuleInfo stale in plan.RemoveStale)
                    {
                        try { FirewallManager.Instance.Rules.Remove((IFirewallRule)stale.Rule!); } catch (Exception) { }
                    }

                    if (plan.MissingProfiles != 0)
                    {
                        string name = FirewallPlan.RuleName(server.Name);

                        // Our own older rules for this exe (one network type only): replace them with one for all
                        foreach (FirewallRuleInfo old in rules.Where(r => FirewallPlan.IsOurs(r) && r.Inbound && FirewallPlan.SamePath(r.Application, exe)))
                        {
                            try { FirewallManager.Instance.Rules.Remove((IFirewallRule)old.Rule!); } catch (Exception) { }
                        }

                        IFirewallRule rule = FirewallManager.Instance.CreateApplicationRule(
                            FirewallProfiles.Domain | FirewallProfiles.Private | FirewallProfiles.Public,
                            name, FirewallAction.Allow, exe);
                        rule.Direction = FirewallDirection.Inbound;
                        FirewallManager.Instance.Rules.Add(rule);
                        ActivityLog.Write(server.Name, $"Windows Firewall: players can now connect on {FirewallPlan.Describe(plan.MissingProfiles)} networks (rule \"{name}\").");
                    }
                }
                catch (Exception ex)
                {
                    ActivityLog.Write(server.Name, $"WARNING: Couldn't check the Windows Firewall rules ({ex.Message}). Players outside this PC may not be able to connect.");
                    TrayIcon.Notify(server.Name, "Couldn't set up the Windows Firewall rule. Players may not be able to connect.", NotifyKind.Warning);
                }
            }
        }

        /// <summary>The install folder changed: point this server's rule at the new exe (or drop it; Ensure makes a new one on start).</summary>
        public static void FolderChanged(ASCTServerConfig server, string oldGameDirectory)
        {
            if (!ASCTGlobalConfig.Instance.AutomaticallyCreateFirewallRule) return;
            lock (gate)
            {
                try
                {
                    string oldExe = Path.Combine(oldGameDirectory, ASCTGlobalConfig.relativeEXEPath);
                    foreach (FirewallRuleInfo r in ReadRules().Where(r => FirewallPlan.IsOurs(r) && FirewallPlan.SamePath(r.Application, oldExe)))
                    {
                        try { FirewallManager.Instance.Rules.Remove((IFirewallRule)r.Rule!); } catch (Exception) { }
                    }
                }
                catch (Exception) { }
            }
            Ensure(server);
        }

        private static List<FirewallRuleInfo> ReadRules()
        {
            var list = new List<FirewallRuleInfo>();
            foreach (IFirewallRule r in FirewallManager.Instance.Rules.ToList())
            {
                try
                {
                    list.Add(new FirewallRuleInfo
                    {
                        Name = r.FriendlyName ?? r.Name ?? "",
                        Application = r.ApplicationName,
                        Inbound = r.Direction == FirewallDirection.Inbound,
                        Allow = r.Action == FirewallAction.Allow,
                        Enabled = r.IsEnable,
                        Profiles = (int)r.Profiles,
                        Rule = r
                    });
                }
                catch (Exception) { }
            }
            return list;
        }
    }
}
