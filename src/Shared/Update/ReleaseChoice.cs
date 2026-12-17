using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Shared
{
    // WHICH RELEASE FITS THIS GAME, as pure functions: no file, no network, no Unity, so
    // tests/update holds the choice to account. See docs/in-game-update.md, "Game versions".
    //
    // A release names the game builds it works on in a hidden line of its notes, an HTML comment
    // GitHub does not show:
    //     <!-- game-builds: from 2026/09/03--11:45; tested 2026/09/03--11:45, 2026/11/19--13:34:38 -->
    // A build is the game's BuildDate stamp, what the title screen shows after "Build_", compared
    // as a date (with or without seconds). "from" is the oldest build the release works on, and
    // there is no upper limit: a build newer than every release names is unknown, and the newest
    // release is tried there. "tested" are the builds it was played on. A release without the
    // line fits every build, as every release before the line did.
    //
    // The line only steers which release is offered. What is downloaded is verified as ever
    // (UpdateFlow, UpdateRules): a line cannot point anywhere.
    //
    // Kept out of UpdateRules on purpose: that file is compiled into the preloader step too, and
    // this choice has no business there.
    internal static class ReleaseChoice
    {
        // one request, one page: the newest releases, enough to find one that fits
        internal const string ListApi = "https://api.github.com/repos/" + UpdateRules.Repo + "/releases?per_page=30";

        private static readonly Regex Hidden = new Regex(@"<!--.*?-->", RegexOptions.Singleline);
        private static readonly Regex Line = new Regex(@"<!--\s*game-builds:(.*?)-->", RegexOptions.Singleline);
        private static readonly string[] BuildFormats = { "yyyy/MM/dd--HH:mm:ss", "yyyy/MM/dd--HH:mm" };

        // a release as the choice sees it: the version it is compared by, and its notes
        internal sealed class Release
        {
            internal string Version;
            internal string Body;
        }

        // what a release's line says. Named false: there is no line, and the release fits any build.
        internal sealed class Builds
        {
            internal bool Named;
            internal DateTime? From;
            internal List<DateTime> Tested = new List<DateTime>();
        }

        internal enum Outcome
        {
            Offer,              // Index is the release to offer
            UpToDate,           // nothing newer than what is installed
            NeedsNewerGame,     // something newer exists (Newest), but none of it fits this game
            AlreadyFits,        // repair: the release made for this game is the one installed
            NoneFits,           // repair: no release fits this game
        }

        internal sealed class Choice
        {
            internal Outcome Outcome;
            internal int Index = -1;
            internal string Newest = "";
        }

        // a build stamp as a date; null when it does not read as one (or is empty: unknown)
        internal static DateTime? ParseBuild(string text)
        {
            DateTime at;
            if (DateTime.TryParseExact((text ?? "").Trim(), BuildFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out at))
            {
                return at;
            }
            return null;
        }

        internal static Builds ReadBuilds(string body)
        {
            var builds = new Builds();
            Match m = Line.Match(body ?? "");
            if (!m.Success)
            {
                return builds;
            }
            builds.Named = true;
            foreach (string raw in m.Groups[1].Value.Split(';'))
            {
                string part = raw.Trim();
                if (part.StartsWith("from ", StringComparison.Ordinal))
                {
                    builds.From = ParseBuild(part.Substring(5));
                }
                else if (part.StartsWith("tested ", StringComparison.Ordinal))
                {
                    foreach (string build in part.Substring(7).Split(','))
                    {
                        DateTime? at = ParseBuild(build);
                        if (at.HasValue)
                        {
                            builds.Tested.Add(at.Value);
                        }
                    }
                }
            }
            return builds;
        }

        // the notes as a player reads them: the hidden line, and any other comment, left out
        internal static string WithoutHidden(string body)
        {
            return Hidden.Replace(body ?? "", "");
        }

        // No line, an unknown game build or an unreadable "from": it fits, as before the line.
        internal static bool Fits(Builds builds, DateTime? game)
        {
            return !builds.Named || !game.HasValue || !builds.From.HasValue || game.Value >= builds.From.Value;
        }

        internal static bool TestedOn(Builds builds, DateTime? game)
        {
            return game.HasValue && builds.Tested.Contains(game.Value);
        }

        // The release to offer, from the list GitHub gave (any order; one with no version is
        // passed over). Check for updates offers the newest release newer than what is installed
        // that fits this game, and never an older one. Repair offers the release made for this
        // game, newer or older: the newest whose tested builds hold this one, else the newest
        // that fits.
        internal static Choice Choose(IList<Release> releases, string gameBuild, string installed, bool repair)
        {
            DateTime? game = ParseBuild(gameBuild);
            var order = new List<int>();
            for (int i = 0; i < releases.Count; i++)
            {
                if (releases[i] != null && UpdateRules.ParseVersion(releases[i].Version) != null)
                {
                    order.Add(i);
                }
            }
            // newest first; a tie keeps GitHub's order
            order.Sort((a, b) => Compare(releases[b].Version, releases[a].Version) != 0
                ? Compare(releases[b].Version, releases[a].Version) : a.CompareTo(b));

            if (repair)
            {
                int pick = -1;
                foreach (int i in order)
                {
                    if (TestedOn(ReadBuilds(releases[i].Body), game))
                    {
                        pick = i;
                        break;
                    }
                }
                if (pick < 0)
                {
                    foreach (int i in order)
                    {
                        if (Fits(ReadBuilds(releases[i].Body), game))
                        {
                            pick = i;
                            break;
                        }
                    }
                }
                if (pick < 0)
                {
                    return new Choice { Outcome = Outcome.NoneFits };
                }
                if (Compare(releases[pick].Version, installed) == 0)
                {
                    return new Choice { Outcome = Outcome.AlreadyFits, Index = pick };
                }
                return new Choice { Outcome = Outcome.Offer, Index = pick };
            }

            string newest = "";
            foreach (int i in order)
            {
                if (!UpdateRules.IsNewer(releases[i].Version, installed))
                {
                    break;      // newest first: everything after this is no newer either
                }
                if (newest.Length == 0)
                {
                    newest = releases[i].Version;
                }
                if (Fits(ReadBuilds(releases[i].Body), game))
                {
                    return new Choice { Outcome = Outcome.Offer, Index = i, Newest = newest };
                }
            }
            return newest.Length == 0 ? new Choice { Outcome = Outcome.UpToDate }
                : new Choice { Outcome = Outcome.NeedsNewerGame, Newest = newest };
        }

        // -1, 0 or 1 by version; versions that do not parse are equal to nothing but themselves
        internal static int Compare(string a, string b)
        {
            if (UpdateRules.IsNewer(a, b))
            {
                return 1;
            }
            if (UpdateRules.IsNewer(b, a))
            {
                return -1;
            }
            return UpdateRules.ParseVersion(a) != null && UpdateRules.ParseVersion(b) != null ? 0 : string.CompareOrdinal(a ?? "", b ?? "");
        }
    }
}
