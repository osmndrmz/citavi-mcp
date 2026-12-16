using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn.Handlers
{
    /// <summary>Attachments (Standorte): attach local files, list and download (incl. cloud projects).</summary>
    internal static class AttachmentHandlers
    {
        public static void Register(RpcDispatcher d)
        {
            d.Write("attachments.add",
                "Attaches a local file to a reference. mode: auto (default; uses config defaultAttachMode or auto-detects per project), link, copy, or move. " +
                "params: referenceId, path, mode (auto|link|copy|move, default auto), notes?",
                (ctx, p) =>
                {
                    var reference = ctx.Reference(P.Req(p, "referenceId"));
                    var source = P.Req(p, "path");
                    if (!File.Exists(source)) throw new BridgeException("not_found", $"File not found: {source}", 404);

                    var requestedRaw = P.Str(p, "mode")?.Trim().ToLowerInvariant();
                    if (!string.IsNullOrEmpty(requestedRaw)
                        && requestedRaw != "auto"
                        && requestedRaw != "link"
                        && requestedRaw != "copy"
                        && requestedRaw != "move")
                    {
                        throw new BridgeException("bad_request", "mode must be one of: auto, link, copy, move.");
                    }

                    var projectName = Cv.GetString(ctx.Project, "Name");
                    var configuredDefault = BridgeConfig.ReadDefaultAttachMode(projectName);
                    var linkedCount = 0;
                    var copiedCount = 0;
                    var needsDetect = (string.IsNullOrEmpty(requestedRaw) || requestedRaw == "auto")
                                      && configuredDefault == "auto"
                                      && !ctx.IsCloud;
                    if (needsDetect)
                    {
                        (linkedCount, copiedCount) = CountProjectAttachmentStyles(ctx);
                    }

                    var mode = ResolveAttachMode(requestedRaw, configuredDefault, ctx.IsCloud, linkedCount, copiedCount);
                    var details = new Dictionary<string, object>
                    {
                        ["requestedMode"] = string.IsNullOrEmpty(requestedRaw) ? "auto" : requestedRaw,
                        ["configuredDefaultMode"] = configuredDefault,
                        ["resolvedMode"] = mode,
                    };
                    if (needsDetect)
                    {
                        details["projectLinkedCount"] = linkedCount;
                        details["projectCopiedCount"] = copiedCount;
                    }

                    // Citavi 6: Location(Reference, LocationType, LinkedResource, string callNumber).
                    // LinkedResource(string path, AttachmentAction, AttachmentNaming) lets Citavi itself copy/move
                    // the file into the project's attachments (and upload it for cloud projects).
                    var linkedType = Cv.RequireType("SwissAcademic.Citavi.LinkedResource");
                    object linked;
                    if (mode == "link")
                    {
                        linked = Cv.Create(linkedType, source);
                    }
                    else
                    {
                        var ctor = linkedType.GetConstructors().FirstOrDefault(c => c.GetParameters().Length == 3 && c.GetParameters()[0].ParameterType == typeof(string))
                                   ?? throw new BridgeException("api_mismatch", "LinkedResource(string, AttachmentAction, AttachmentNaming) not found.", 500);
                        var ps = ctor.GetParameters();
                        var action = Cv.EnumValue(ps[1].ParameterType, mode == "move" ? new[] { "Move" } : new[] { "Copy" });
                        var attachNaming = BridgeConfig.ReadDefaultAttachNaming();
                        var namingCandidates = attachNaming == "auto"
                            ? new[] { "Auto", "Keep", "Original", "None", "Default" }
                            : attachNaming == "rename"
                                ? new[] { "Rename", "Auto", "Keep" }
                                : new[] { "Keep", "Original", "OriginalFileName", "KeepOriginal", "None", "Default" };
                        var naming = Cv.EnumValue(ps[2].ParameterType, namingCandidates, fallbackToFirst: true);
                        details["attachmentAction"] = action?.ToString();
                        details["attachmentNaming"] = naming?.ToString();
                        details["attachmentActionValues"] = Enum.GetNames(ps[1].ParameterType);
                        details["attachmentNamingValues"] = Enum.GetNames(ps[2].ParameterType);
                        if (action == null) throw new BridgeException("api_mismatch", $"AttachmentAction has no '{mode}'. Values: {string.Join(", ", Enum.GetNames(ps[1].ParameterType))}", 500);
                        linked = ctor.Invoke(new[] { source, action, naming });
                    }

                    var locationType = Enum.Parse(Cv.RequireType("SwissAcademic.Citavi.LocationType"), "ElectronicAddress");
                    var location = Cv.Create(Cv.RequireType("SwissAcademic.Citavi.Location"), reference, locationType, linked, "");
                    var notes = P.Str(p, "notes");
                    if (notes != null) Cv.SetFromString(location, "Notes", notes);
                    location = Cv.AddTo(Cv.Get(reference, "Locations"), location);

                    var linkedErr = Cv.GetString(linked, "ErrorMessage");
                    if (!string.IsNullOrEmpty(linkedErr)) details["linkedResourceError"] = linkedErr;

                    return new
                    {
                        attachment = Attachments.Describe(location, reference).ToJson(),
                        details,
                        note = ctx.IsCloud && mode != "link" ? "Cloud project: Citavi uploads the file in the background." : null,
                    };
                });

            d.Read("attachments.list",
                "Files/URLs of references incl. cloud status. params: referenceIds[]?, categoryPath?, query?, onlyMissing=false, onlyPdf=false, limit=500",
                (ctx, p) =>
                {
                    var infos = Select(ctx, p).ToList();
                    if (P.Bool(p, "onlyMissing", false)) infos = infos.Where(i => !i.AvailableLocally && i.Storage != "url").ToList();
                    if (P.Bool(p, "onlyPdf", false)) infos = infos.Where(IsPdf).ToList();
                    return new
                    {
                        projectIsCloud = ctx.IsCloud,
                        total = infos.Count,
                        missingLocally = infos.Count(i => !i.AvailableLocally && i.Storage != "url"),
                        items = infos.Take(P.Int(p, "limit", 500)).Select(i => i.ToJson()).ToList(),
                    };
                });

            d.Read("attachments.verify",
                "Checks whether local/linked attachments still exist on disk and whether cloud attachments are cached locally. " +
                "params: referenceIds[]?, categoryPath?, onlyBroken=true, onlyPdf=false, limit=2000",
                (ctx, p) =>
                {
                    var infos = Select(ctx, p).ToList();
                    if (P.Bool(p, "onlyPdf", false)) infos = infos.Where(IsPdf).ToList();
                    var onlyBroken = P.Bool(p, "onlyBroken", true);
                    var limit = P.Int(p, "limit", 2000);

                    var items = new List<object>();
                    var brokenLocal = 0;
                    var missingCloud = 0;
                    var ok = 0;
                    foreach (var info in infos)
                    {
                        string status;
                        string hint = null;
                        if (info.Storage == "url")
                        {
                            status = "url";
                        }
                        else if (info.Storage == "linked")
                        {
                            if (info.AvailableLocally) { status = "ok"; ok++; }
                            else
                            {
                                status = "broken_link";
                                hint = "Linked file is missing on disk. Move the PDF back, or re-attach it with citavi_attach_file.";
                                brokenLocal++;
                            }
                        }
                        else if (info.Storage == "local")
                        {
                            if (info.AvailableLocally) { status = "ok"; ok++; }
                            else
                            {
                                status = "missing_from_project";
                                hint = "Copied PDF is no longer in the project's attachments folder.";
                                brokenLocal++;
                            }
                        }
                        else if (info.Storage == "cloud")
                        {
                            if (info.AvailableLocally) { status = "ok"; ok++; }
                            else
                            {
                                status = "cloud_not_downloaded";
                                hint = "Cloud attachment not cached locally. Use citavi_download_attachments to fetch it.";
                                missingCloud++;
                            }
                        }
                        else
                        {
                            status = info.AvailableLocally ? "ok" : "unknown";
                            if (status == "ok") ok++; else brokenLocal++;
                        }

                        if (onlyBroken && status == "ok") continue;
                        if (onlyBroken && status == "url") continue;

                        var row = info.ToJson();
                        row["status"] = status;
                        if (hint != null) row["hint"] = hint;
                        items.Add(row);
                        if (items.Count >= limit) break;
                    }

                    return new
                    {
                        projectIsCloud = ctx.IsCloud,
                        scanned = infos.Count,
                        ok,
                        brokenLocal,
                        missingCloud,
                        items,
                    };
                });

            // Does not change the Citavi project, therefore allowed in read-only mode.
            d.Read("attachments.download",
                "Downloads attachments (Citavi fetches cloud files with your Citavi login) and copies them to a local folder. " +
                "params: referenceIds[]?, locationIds[]?, categoryPath?, query?, targetFolder?, naming (citation|original, default citation), " +
                "onlyPdf=true, overwrite=false, timeoutSeconds=300, limit=200",
                (ctx, p) =>
                {
                    var infos = Select(ctx, p).Where(i => i.Storage != "url").ToList();
                    var locationIds = P.StrList(p, "locationIds");
                    if (locationIds.Count > 0) infos = infos.Where(i => locationIds.Contains(i.LocationId, StringComparer.OrdinalIgnoreCase)).ToList();
                    if (P.Bool(p, "onlyPdf", true)) infos = infos.Where(IsPdf).ToList();
                    infos = infos.Take(P.Int(p, "limit", 200)).ToList();

                    var targetFolder = P.Str(p, "targetFolder") ?? BridgeConfig.Current?.EffectiveDownloadFolder
                                       ?? throw new BridgeException("bad_request", "targetFolder is required.");
                    var naming = BridgeConfig.NormalizeDownloadNaming(P.Str(p, "naming") ?? BridgeConfig.ReadDefaultDownloadNaming());
                    var overwrite = P.Bool(p, "overwrite", false);
                    var timeout = TimeSpan.FromSeconds(P.Int(p, "timeoutSeconds", 300));

                    // Step 1 (UI thread): ask Citavi to download everything that is not local yet.
                    var jobs = infos.Select(i =>
                    {
                        var log = new List<string>();
                        Task task = null;
                        if (!i.AvailableLocally) task = Attachments.StartDownload(i.Location, ctx.Project, log);
                        return (Info: i, Task: task, Log: log, WasLocal: i.AvailableLocally);
                    }).ToList();

                    // Step 2 (worker thread): wait, re-resolve, copy.
                    return new Continuation(() =>
                    {
                        var deadline = DateTime.UtcNow + timeout;
                        var producedPaths = jobs.Select(j =>
                        {
                            var remaining = deadline - DateTime.UtcNow;
                            return Attachments.Wait(j.Task, remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero, j.Log);
                        }).ToList();

                        var refreshed = ctx.Ui(() => jobs.Select(j => Attachments.Describe(j.Info.Location, j.Info.Reference)).ToList());

                        Directory.CreateDirectory(targetFolder);
                        var results = new List<object>();
                        var missing = 0;
                        for (var k = 0; k < jobs.Count; k++)
                        {
                            var info = refreshed[k];
                            var source = info.AvailableLocally ? info.LocalPath
                                       : producedPaths[k] != null && File.Exists(producedPaths[k]) ? producedPaths[k] : null;

                            if (source == null)
                            {
                                missing++;
                                results.Add(new
                                {
                                    status = "not_available",
                                    referenceId = info.ReferenceId,
                                    locationId = info.LocationId,
                                    fileName = info.FileName,
                                    storage = info.Storage,
                                    hint = "Citavi has not downloaded the file. Open it once in Citavi or check the cloud sync, then retry.",
                                    tried = jobs[k].Log,
                                });
                                continue;
                            }

                            var fileName = ctx.Ui(() => Attachments.TargetFileName(info, naming));
                            var target = Path.Combine(targetFolder, fileName);
                            if (File.Exists(target) && !overwrite)
                            {
                                if (new FileInfo(target).Length == new FileInfo(source).Length)
                                {
                                    results.Add(new { status = "already_there", referenceId = info.ReferenceId, locationId = info.LocationId, path = target });
                                    continue;
                                }
                                target = Attachments.UniquePath(targetFolder, fileName);
                            }
                            File.Copy(source, target, true);
                            results.Add(new
                            {
                                status = jobs[k].WasLocal ? "copied" : "downloaded",
                                referenceId = info.ReferenceId,
                                locationId = info.LocationId,
                                path = target,
                                citaviPath = info.LocalPath,
                            });
                        }

                        return new
                        {
                            targetFolder,
                            total = results.Count,
                            ok = results.Count - missing,
                            notAvailable = missing,
                            items = results,
                        };
                    });
                });
        }

        /// <summary>References selected by referenceIds / categoryPath / query (default: all), expanded to electronic locations.</summary>
        private static IEnumerable<AttachmentInfo> Select(CitaviContext ctx, JObject p)
        {
            IEnumerable<object> refs;
            var ids = P.StrList(p, "referenceIds");
            if (ids.Count > 0) refs = ids.Select(ctx.Reference);
            else
            {
                refs = ctx.References;
                var paths = P.CategoryPaths(p, "categoryPath");
                if (paths.Count > 0)
                {
                    var cat = ctx.RequireCategory(paths[0]);
                    refs = refs.Where(r => Cv.Contains(Cv.Get(r, "Categories"), cat));
                }
                var query = P.Str(p, "query");
                if (query != null)
                {
                    refs = refs.Where(r => ((Cv.GetString(r, "Title") ?? "") + " " + (Cv.GetString(r, "ShortTitle") ?? ""))
                        .IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
                }
            }
            return refs.SelectMany(r => Attachments.ElectronicLocations(r).Select(l => Attachments.Describe(l, r)));
        }

        private static bool IsPdf(AttachmentInfo i) =>
            (i.FileName ?? i.Address ?? "").EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);

        internal static string ResolveAttachMode(string requestedMode, string configuredDefault, bool isCloud, int linkedCount, int copiedCount)
        {
            var req = requestedMode?.Trim().ToLowerInvariant();
            if (req == "link" || req == "copy" || req == "move") return req;

            var cfg = BridgeConfig.NormalizeAttachMode(configuredDefault);
            if (cfg == "link" || cfg == "copy" || cfg == "move") return cfg;

            if (isCloud) return "copy";
            return linkedCount > 0 && linkedCount >= copiedCount ? "link" : "copy";
        }

        private static (int Linked, int Copied) CountProjectAttachmentStyles(CitaviContext ctx)
        {
            var linked = 0;
            var copied = 0;
            foreach (var r in ctx.References)
            {
                foreach (var loc in Attachments.ElectronicLocations(r))
                {
                    var rt = Cv.Get(Cv.Get(loc, "Address"), "LinkedResourceType")?.ToString();
                    if (string.Equals(rt, "AbsoluteFileUri", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(rt, "RelativeFileUri", StringComparison.OrdinalIgnoreCase))
                        linked++;
                    else if (string.Equals(rt, "AttachmentFile", StringComparison.OrdinalIgnoreCase)
                             || string.Equals(rt, "AttachmentRemote", StringComparison.OrdinalIgnoreCase))
                        copied++;
                }
            }
            return (linked, copied);
        }
    }
}
