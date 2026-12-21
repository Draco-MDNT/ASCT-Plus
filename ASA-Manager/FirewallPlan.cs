using System;
using System.Collections.Generic;
using System.Linq;

namespace ARKServerCreationTool
{
    /// <summary>One Windows Firewall rule, as far as <see cref="FirewallPlan"/> cares. Profiles: 1 = Domain, 2 = Private, 4 = Public.</summary>
    public class FirewallRuleInfo
    {
        public string Name = "";
        public string? Application;
        public bool Inbound;
        public bool Allow;
        public bool Enabled;
        public int Profiles;
        /// <summary>The real rule, so <see cref="ServerFirewall"/> can change it.</summary>
        public object? Rule;
    }

    /// <summary>
    /// Works out what to change so players can reach a server's ArkAscendedServer.exe, without touching Windows.
    /// Kept apart from <see cref="ServerFirewall"/> so it can be tested.
    /// </summary>
    public static class FirewallPlan
    {
        public const int Domain = 1, Private = 2, Public = 4, AllProfiles = Domain | Private | Public;

        /// <summary>Old name every ASCT/ASCT+ server rule used to share.</summary>
        public const string LegacyRuleName = "Rule for ARK SA (Created by ASCT)";

        public static string RuleName(string serverName) => $"ARK SA - {serverName} (ASCT+)";

        public static bool IsOurs(FirewallRuleInfo r) =>
            r.Name == LegacyRuleName || (r.Name.StartsWith("ARK SA - ", StringComparison.Ordinal) && r.Name.EndsWith(" (ASCT+)", StringComparison.Ordinal));

        public class Result
        {
            /// <summary>Enabled inbound block rules for this exe (Windows adds them when its "Allow access?" pop-up is dismissed). Block beats allow, so they're turned off.</summary>
            public List<FirewallRuleInfo> TurnOff = new List<FirewallRuleInfo>();
            /// <summary>Profiles no allow rule covers yet; 0 = nothing to add. The new rule is made for all three anyway.</summary>
            public int MissingProfiles;
            /// <summary>Our own rules pointing at an ArkAscendedServer.exe that isn't there anymore (server moved or deleted).</summary>
            public List<FirewallRuleInfo> RemoveStale = new List<FirewallRuleInfo>();
        }

        /// <param name="exePath">This server's ArkAscendedServer.exe.</param>
        /// <param name="exeExists">Tells whether an exe path exists (File.Exists in the app; faked in tests).</param>
        public static Result Plan(IEnumerable<FirewallRuleInfo> rules, string exePath, Func<string, bool> exeExists)
        {
            var result = new Result();
            List<FirewallRuleInfo> all = rules.ToList();
            List<FirewallRuleInfo> forExe = all.Where(r => r.Inbound && SamePath(r.Application, exePath)).ToList();

            result.TurnOff = forExe.Where(r => r.Enabled && !r.Allow).ToList();

            int covered = forExe.Where(r => r.Enabled && r.Allow).Aggregate(0, (p, r) => p | (r.Profiles & AllProfiles));
            result.MissingProfiles = AllProfiles & ~covered;

            result.RemoveStale = all.Where(r => IsOurs(r) && !string.IsNullOrWhiteSpace(r.Application) &&
                                                !SamePath(r.Application, exePath) &&
                                                r.Application!.EndsWith("ArkAscendedServer.exe", StringComparison.OrdinalIgnoreCase) &&
                                                !exeExists(Expand(r.Application)))
                                    .ToList();
            return result;
        }

        public static string Describe(int profiles)
        {
            var names = new List<string>();
            if ((profiles & Private) != 0) names.Add("Private");
            if ((profiles & Public) != 0) names.Add("Public");
            if ((profiles & Domain) != 0) names.Add("Domain");
            return names.Count == 0 ? "none" : string.Join(", ", names);
        }

        public static bool SamePath(string? a, string? b)
        {
            if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
            return string.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase);
        }

        private static string Expand(string path) => Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));

        private static string Normalize(string path) => Expand(path).Replace('/', '\\').TrimEnd('\\');
    }
}
