using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Shared
{
    // The steps of an update, each started by a button and ending where it says: Check ends at
    // what it found, and only Download goes on, to staged files and a plan. It runs on a thread
    // of its own and touches no Unity object; the window reads Step and Done every frame.
    // Check has one other caller, ModUpdate's check at startup, which reads the answer and never
    // calls Download.
    //
    // WHICH RELEASE: one request for the release list, and ReleaseChoice picks the one that fits
    // this game's build. Check for updates only ever goes up; a repair (the coral notice's button)
    // may go down to the release made for this game. The steps after are the same either way.
    //
    // WHAT IS CHECKED, before anything is staged: the release names a version; the asset's
    // address is github.com, this repository, this tag, that file; GitHub lists a sha256 for
    // the file, which the bytes must match; the zip stays inside the mod's folders; the DLL
    // inside says the version the release promised.
    internal sealed class UpdateFlow
    {
        internal enum Step { Checking, UpToDate, Offer, Downloading, Unpacking, Ready, Failed, Closed }

        // the few words of GitHub's answer the update reads. Newtonsoft, which the game ships:
        // JsonUtility drops an array of a type from an assembly Unity did not load itself.
        private sealed class ReleaseJson
        {
            internal string tag_name;
            internal string body;
            internal bool draft;
            internal bool prerelease;
            internal List<AssetJson> assets = new List<AssetJson>();
        }

        private sealed class AssetJson
        {
            internal string name;
            internal long size;
            internal string digest;
            internal string browser_download_url;
        }

        // the list GitHub gives, newest first; anything in it that is not an object is skipped
        private static List<ReleaseJson> ParseReleases(string text)
        {
            JArray root;
            try
            {
                root = JArray.Parse(text);
            }
            catch (JsonException e)
            {
                throw new UpdateFailure("release-bad", e.Message);
            }
            var releases = new List<ReleaseJson>();
            foreach (JToken token in root)
            {
                var release = token as JObject;
                if (release != null)
                {
                    releases.Add(ParseRelease(release));
                }
            }
            return releases;
        }

        private static ReleaseJson ParseRelease(JObject root)
        {
            var release = new ReleaseJson
            {
                tag_name = Value<string>(root, "tag_name"),
                body = Value<string>(root, "body"),
                draft = Value<bool>(root, "draft"),
                prerelease = Value<bool>(root, "prerelease"),
            };
            var assets = root["assets"] as JArray;
            if (assets != null)
            {
                foreach (JToken token in assets)
                {
                    var asset = token as JObject;
                    if (asset != null)
                    {
                        release.assets.Add(new AssetJson
                        {
                            name = Value<string>(asset, "name"),
                            size = Value<long>(asset, "size"),
                            digest = Value<string>(asset, "digest"),
                            browser_download_url = Value<string>(asset, "browser_download_url"),
                        });
                    }
                }
            }
            return release;
        }

        // the value when it is one of that type, or nothing: a field of the wrong shape reads
        // as missing, and the checks after this refuse a release with one missing
        private static T Value<T>(JObject source, string key)
        {
            var value = source[key] as JValue;
            return value != null && value.Value is T ? (T)value.Value : default(T);
        }

        internal sealed class Part
        {
            internal UpdateRules.Mod Mod;
            internal string Installed;
            internal string Version;
            internal string Asset;
            internal string Url;
            internal long Size;
            internal string Sha;
            internal List<string> Strays;       // copies of the DLL outside its proper folder
        }

        private readonly UpdateDisk _disk;
        private readonly Assembly _assembly;
        private readonly string _name;
        private readonly string _version;
        private readonly string _build;
        private readonly bool _repair;
        private readonly UpdateNet _net = new UpdateNet();

        private volatile Step _step = Step.Closed;
        private volatile bool _downloading;
        private long _done;

        // repair: offer the release made for this game's build, older or newer than what is
        // installed. Built on the main thread, where the game's build was read.
        internal UpdateFlow(UpdateDisk disk, Assembly assembly, string name, string version, bool repair = false)
        {
            _disk = disk;
            _assembly = assembly;
            _name = name;
            _version = version;
            _build = ModUpdate.GameBuild;
            _repair = repair;
#if DEBUG
            _armed = HarnessUp();
#endif
        }

        internal Step Current { get { return _step; } }
        internal long Done { get { return Interlocked.Read(ref _done); } }
        internal long Total { get; private set; }
        internal string Tag { get; private set; }
        internal string Body { get; private set; }
        internal List<Part> Parts { get; private set; }
        internal bool Repair { get { return _repair; } }
        // why a check ended at UpToDate; Offer when it found one
        internal ReleaseChoice.Outcome Outcome { get; private set; }
        internal string Newest { get; private set; }        // the newest release, when it needs a newer game
        internal string Installed { get; private set; }     // the version the choice went by
        internal bool Untested { get; private set; }        // the offered release names its builds, and not this game's
        internal bool Downgrade { get; private set; }       // the offer is older than what is installed
        internal string FailKind { get; private set; }
        internal string FailDetail { get; private set; }

        internal void Check()
        {
            Run(Step.Checking, Look);
        }

        internal void Download()
        {
            _downloading = true;
            Run(Step.Downloading, Fetch);
        }

        internal void Cancel()
        {
            bool running = _step == Step.Checking || _step == Step.Downloading || _step == Step.Unpacking;
            _step = Step.Closed;
            if (running)
            {
                _net.Cancel();
            }
        }

        private void Run(Step first, Action work)
        {
            _step = first;
            var thread = new Thread(() =>
            {
                try
                {
                    work();
                }
                catch (Exception e)
                {
                    Fail(e);
                }
            });
            thread.IsBackground = true;
            thread.Name = "IslandUpdate";
            thread.Start();
        }

        private void Advance(Step step)
        {
            if (_step != Step.Closed)
            {
                _step = step;
            }
        }

        private void Fail(Exception e)
        {
            // only a download has anything to clear. A check's failure must not: the check at
            // startup can fail while the player's own download is running.
            if (_downloading)
            {
                Discard();
            }
            var failure = e as UpdateFailure;
            if (failure != null && failure.Kind == "cancelled" || _step == Step.Closed)
            {
                _step = Step.Closed;
                return;
            }
            FailKind = failure != null ? failure.Kind
                : e is UpdateZip.Refused ? "zip-unsafe"
                : e is InvalidDataException ? "zip-bad"
                : e is UnauthorizedAccessException ? "denied"
                : IsDiskFull(e) ? "disk"
                : "unknown";
            FailDetail = e.Message;
            Debug.LogWarning("Island update: " + FailKind + " " + e.Message);
            _step = Step.Failed;
        }

        private void Discard()
        {
            try
            {
                if (_disk.Phase.Length == 0)
                {
                    _disk.Discard();
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("Island update: leftovers stay: " + e.Message);
            }
        }

        private static bool IsDiskFull(Exception e)
        {
            int code = e.HResult & 0xFFFF;
            return e is IOException && (code == 112 || code == 39);    // ERROR_DISK_FULL, ERROR_HANDLE_DISK_FULL
        }

        // --- Check: one request for the release list, and what it means for this game
        private void Look()
        {
            var json = new MemoryStream();
            _net.Get(ListAddress(), ApiAllowed, json, UpdateRules.MaxJson, null);
            List<ReleaseJson> releases = ParseReleases(Encoding.UTF8.GetString(json.ToArray()));

            // what is here: an update never adds a mod
            var mods = new List<UpdateRules.Mod>();
            var installed = new Dictionary<string, string>();
            var copies = new Dictionary<string, List<string>>();
            foreach (UpdateRules.Mod mod in UpdateRules.Mods)
            {
                List<string> found = Copies(mod);
                string version = mod.Name == _name ? RunningVersion() : DiskVersion(found);
                if (version != null)
                {
                    mods.Add(mod);
                    installed[mod.Name] = version;
                    copies[mod.Name] = found;
                }
            }
            Newest = "";
            if (mods.Count == 0)
            {
                Outcome = ReleaseChoice.Outcome.UpToDate;
                Advance(Step.UpToDate);
                return;
            }

            // the release is chosen by the first mod here: Island UI by the tag, Island Ex alone
            // by the version in its own zip's name
            UpdateRules.Mod lead = mods[0];
            var candidates = new List<ReleaseChoice.Release>();
            foreach (ReleaseJson release in releases)
            {
                candidates.Add(new ReleaseChoice.Release { Version = LeadVersion(release, lead), Body = release.body });
            }
            ReleaseChoice.Choice choice = ReleaseChoice.Choose(candidates, _build, installed[lead.Name], _repair);
            Installed = installed[lead.Name];
            Newest = choice.Newest.TrimStart('v');
            Outcome = choice.Outcome;
            if (choice.Outcome != ReleaseChoice.Outcome.Offer)
            {
                Advance(Step.UpToDate);
                return;
            }

            ReleaseJson chosen = releases[choice.Index];
            ReleaseChoice.Builds builds = ReleaseChoice.ReadBuilds(chosen.body);
            DateTime? game = ReleaseChoice.ParseBuild(_build);
            Untested = builds.Named && game.HasValue && !ReleaseChoice.TestedOn(builds, game);
            var parts = new List<Part>();
            foreach (UpdateRules.Mod mod in mods)
            {
                AssetJson asset = FindAsset(chosen, mod, installed[mod.Name], _repair);
                if (asset != null)
                {
                    parts.Add(MakePart(chosen, mod, asset, installed[mod.Name], copies[mod.Name]));
                }
            }
            if (parts.Count == 0)
            {
                Outcome = _repair ? ReleaseChoice.Outcome.AlreadyFits : ReleaseChoice.Outcome.UpToDate;
                Advance(Step.UpToDate);
                return;
            }
            Tag = chosen.tag_name;
            Body = ReleaseChoice.WithoutHidden(chosen.body);
            Downgrade = UpdateRules.IsNewer(Installed, candidates[choice.Index].Version);
            Parts = parts;
            long total = 0;
            foreach (Part part in parts)
            {
                total += part.Size;
            }
            Total = total;
            Advance(Step.Offer);
        }

        // what a release is compared by: its tag for Island UI, its zip's version for Island Ex.
        // Null for a draft or a pre-release, which are never offered, and for a release without
        // the mod.
        private static string LeadVersion(ReleaseJson release, UpdateRules.Mod lead)
        {
            if (release.draft || release.prerelease)
            {
                return null;
            }
            if (lead == UpdateRules.Mods[0])
            {
                return release.tag_name;
            }
            foreach (AssetJson asset in release.assets)
            {
                string version = AssetVersion(asset, lead);
                if (version != null)
                {
                    return version;
                }
            }
            return null;
        }

        // the version in a mod's zip name, Island-Ex-v0.9.4.zip; null when it is not that mod's
        private static string AssetVersion(AssetJson asset, UpdateRules.Mod mod)
        {
            string name = asset.name ?? "";
            if (!name.StartsWith(mod.Asset, StringComparison.Ordinal) || !name.EndsWith(".zip", StringComparison.Ordinal))
            {
                return null;
            }
            string version = name.Substring(mod.Asset.Length, name.Length - mod.Asset.Length - 4);
            return UpdateRules.ParseVersion(version) != null ? version : null;
        }

        // the mod's own asset in this release, when it is newer than what is installed; for a
        // repair, when it is any other version. Island UI's version is the tag; Island Ex has its
        // own, in its file name.
        private static AssetJson FindAsset(ReleaseJson release, UpdateRules.Mod mod, string installed, bool repair)
        {
            foreach (AssetJson asset in release.assets)
            {
                string version = AssetVersion(asset, mod);
                if (version != null && (UpdateRules.IsNewer(version, installed) || repair && UpdateRules.IsNewer(installed, version)))
                {
                    return asset;
                }
            }
            return null;
        }

        private Part MakePart(ReleaseJson release, UpdateRules.Mod mod, AssetJson asset, string installed, List<string> copies)
        {
            string url = AssetAddress(release.tag_name, asset);
            string sha = UpdateRules.ParseDigest(asset.digest);
            if (asset.browser_download_url != url)
            {
                throw new UpdateFailure("host", asset.browser_download_url);
            }
            if (sha == null)
            {
                throw new UpdateFailure("no-digest", asset.name);
            }
            if (asset.size <= 0 || asset.size > UpdateRules.MaxAsset)
            {
                throw new UpdateFailure("too-big", asset.size.ToString());
            }
            var strays = new List<string>(copies);
            strays.Remove(UpdateRules.CanonicalDll(mod));
            return new Part
            {
                Mod = mod,
                Installed = installed,
                Version = asset.name.Substring(mod.Asset.Length, asset.name.Length - mod.Asset.Length - 4),
                Asset = asset.name,
                Url = url,
                Size = asset.size,
                Sha = sha,
                Strays = strays,
            };
        }

        // every copy of the mod's DLL under plugins, as a path from the game folder
        private List<string> Copies(UpdateRules.Mod mod)
        {
            var copies = new List<string>();
            string plugins = Path.Combine(_disk.Root, "BepInEx", "plugins");
            foreach (string path in Directory.GetFiles(plugins, mod.Dll, SearchOption.AllDirectories))
            {
                copies.Add(path.Substring(_disk.Root.TrimEnd('\\', '/').Length + 1).Replace('\\', '/'));
            }
            return copies;
        }

        private string DiskVersion(List<string> copies)
        {
            foreach (string copy in copies)
            {
                string version = FileVersion(Path.Combine(_disk.Root, copy.Replace('/', '\\')));
                if (version != null)
                {
                    return version;
                }
            }
            return null;
        }

        private static string FileVersion(string path)
        {
            try { return AssemblyName.GetAssemblyName(path).Version.ToString(3); }
            catch (Exception) { return null; }
        }

        // --- Update: fetch, verify, unpack, and leave a plan for the next start
        private void Fetch()
        {
            _disk.Discard();
            Directory.CreateDirectory(_disk.DownloadDir);
            RequireSpace();
            Interlocked.Exchange(ref _done, 0);

            var plan = new UpdateDisk.Plan();
            foreach (Part part in Parts)
            {
                string zip = Path.Combine(_disk.DownloadDir, part.Asset + ".part");
                using (var file = new FileStream(zip, FileMode.Create, FileAccess.Write))
                {
                    _net.Get(part.Url, AssetAllowed, file, part.Size, n => Interlocked.Add(ref _done, n));
                }
                // the file is the one the release lists, or it goes no further
                if (new FileInfo(zip).Length != part.Size)
                {
                    throw new UpdateFailure("interrupted", part.Asset);
                }
                if (UpdateDisk.Hash(zip) != part.Sha)
                {
                    throw new UpdateFailure("digest", part.Asset);
                }

                Advance(Step.Unpacking);
                List<UpdateZip.Unpacked> files = UpdateZip.Unpack(zip, part.Mod, _disk.StagedDir);
                string dll = Path.Combine(_disk.StagedDir, UpdateRules.CanonicalDll(part.Mod).Replace('/', '\\'));
                if (FileVersion(dll) != part.Version)
                {
                    throw new UpdateFailure("wrong-version", FileVersion(dll) ?? "");
                }
                plan.Mods.Add(new UpdateDisk.ModChange { Name = part.Mod.Name, From = part.Installed, To = part.Version });
                foreach (UpdateZip.Unpacked file in files)
                {
                    string now = UpdateDisk.Hash(Path.Combine(_disk.Root, file.Path.Replace('/', '\\')));
                    if (now != file.Hash)
                    {
                        plan.Files.Add(new UpdateDisk.FileChange { Path = file.Path, Now = file.Hash, Was = now });
                    }
                }
                foreach (string stray in part.Strays)
                {
                    plan.Files.Add(new UpdateDisk.FileChange
                    {
                        Path = stray,
                        Now = "",
                        Was = UpdateDisk.Hash(Path.Combine(_disk.Root, stray.Replace('/', '\\'))),
                    });
                }
                Advance(Step.Downloading);
            }

            if (_step == Step.Closed)
            {
                throw new UpdateFailure("cancelled");
            }
            WritePatcher();
            _disk.WritePlan(plan);
            UpdateDisk.DeleteTree(_disk.DownloadDir);
            _disk.MarkStaged();     // last: until here, the next start finds nothing to do
            Advance(Step.Ready);
        }

        private void RequireSpace()
        {
            // the zip, its contents, and the old files kept for the way back
            long need = Total * 4;
            long free;
            try { free = new DriveInfo(Path.GetPathRoot(_disk.Dir)).AvailableFreeSpace; }
            catch (Exception) { return; }   // unknown: the writes will say
            if (free < need)
            {
                throw new UpdateFailure("disk", UpdateRules.Size(need));
            }
        }

        // the preloader step travels inside the mod and is put in place the first time it is
        // wanted, so a game that never updates never has it
        private void WritePatcher()
        {
            string target = Path.Combine(_disk.Root, "BepInEx", "patchers", "IslandUpdate", "IslandUpdateSwap1.dll");
            using (Stream resource = _assembly.GetManifestResourceStream("IslandUpdateSwap1.dll"))
            {
                if (resource == null)
                {
                    throw new UpdateFailure("unknown", "the update step is missing from this build");
                }
                var bytes = new byte[resource.Length];
                int read = 0;
                while (read < bytes.Length)
                {
                    read += resource.Read(bytes, read, bytes.Length - read);
                }
                // already there from an earlier update, it was loaded at this start and is locked
                if (File.Exists(target) && File.ReadAllBytes(target).Length == bytes.Length)
                {
                    return;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.WriteAllBytes(target, bytes);
            }
        }

        // --- where requests go: the official release, in every build a player can have. A
        // DEBUG build in an armed harness session can be pointed at a local fixture; a Release
        // build, which is every build that ships, has none of this code (the publish gate
        // refuses a DLL with the variable's name in it).
#if DEBUG
        internal static string TestSource { get { return Armed("ISLAND_UPDATE_TEST_SOURCE"); } }

        private static bool _armed;

        // the harness unloads itself unless it was armed for this launch, so it being up is the
        // proof. Asked on the main thread: a Unity object cannot be judged from the worker.
        private static bool HarnessUp()
        {
            foreach (BepInEx.PluginInfo info in BepInEx.Bootstrap.Chainloader.PluginInfos.Values)
            {
                if (info.Metadata.GUID.EndsWith(".islandtest", StringComparison.Ordinal) && info.Instance != null)
                {
                    return true;
                }
            }
            return false;
        }

        private static string Armed(string variable)
        {
            string value = Environment.GetEnvironmentVariable(variable);
            return _armed && !string.IsNullOrEmpty(value) ? value : null;
        }

        private static bool LocalTest(Uri uri)
        {
            return TestSource != null && uri.Host == new Uri(TestSource).Host;
        }

        private string RunningVersion()
        {
            return Armed("ISLAND_UPDATE_TEST_PRETEND") ?? _version;
        }

        private static string ListAddress()
        {
            return TestSource != null ? TestSource + "/repos/" + UpdateRules.Repo + "/releases?per_page=30" : ReleaseChoice.ListApi;
        }

        private static string AssetAddress(string tag, AssetJson asset)
        {
            return TestSource != null ? TestSource + "/download/" + tag + "/" + asset.name : UpdateRules.AssetUrl(tag, asset.name);
        }

        private static bool ApiAllowed(Uri uri)
        {
            return LocalTest(uri) || UpdateRules.ApiAllowed(uri);
        }

        private static bool AssetAllowed(Uri uri)
        {
            return LocalTest(uri) || UpdateRules.AssetAllowed(uri);
        }
#else
        private string RunningVersion()
        {
            return _version;
        }

        private static string ListAddress()
        {
            return ReleaseChoice.ListApi;
        }

        private static string AssetAddress(string tag, AssetJson asset)
        {
            return UpdateRules.AssetUrl(tag, asset.name);
        }

        private static bool ApiAllowed(Uri uri)
        {
            return UpdateRules.ApiAllowed(uri);
        }

        private static bool AssetAllowed(Uri uri)
        {
            return UpdateRules.AssetAllowed(uri);
        }
#endif
    }
}
