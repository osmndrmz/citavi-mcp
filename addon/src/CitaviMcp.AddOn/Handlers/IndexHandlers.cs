using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CitaviMcp.AddOn.Handlers
{
    /// <summary>Exposes project manifest metadata for citavi-index.exe (ADR 0003).</summary>
    internal static class IndexHandlers
    {
        public static void Register(RpcDispatcher d)
        {
            d.Read("index.manifest",
                "Returns all references, metadata, attachment fingerprints, and knowledge items of the active project for fulltext indexing.",
                (ctx, p) =>
                {
                    var refs = new List<object>();
                    foreach (var r in ctx.References)
                    {
                        var attachments = new List<object>();
                        foreach (var loc in Attachments.ElectronicLocations(r))
                        {
                            var info = Attachments.Describe(loc, r);
                            long fileSize = 0;
                            long lastWriteUtcTicks = 0;
                            if (info.AvailableLocally && !string.IsNullOrWhiteSpace(info.LocalPath))
                            {
                                try
                                {
                                    var fi = new FileInfo(info.LocalPath);
                                    if (fi.Exists)
                                    {
                                        fileSize = fi.Length;
                                        lastWriteUtcTicks = fi.LastWriteTimeUtc.Ticks;
                                    }
                                }
                                catch
                                {
                                    // Ignore transient filesystem errors.
                                }
                            }

                            attachments.Add(new
                            {
                                locationId = info.LocationId,
                                fileName = info.FileName,
                                localPath = info.AvailableLocally ? info.LocalPath : null,
                                storage = info.Storage,
                                availableLocally = info.AvailableLocally,
                                fileSize,
                                lastWriteUtcTicks,
                            });
                        }

                        var knowledgeItems = Cv.Items(Cv.Get(r, "Quotations")).Select(k => new
                        {
                            id = Cv.Get(k, "Id")?.ToString(),
                            type = Cv.Get(k, "QuotationType")?.ToString() ?? Cv.Get(k, "KnowledgeItemType")?.ToString(),
                            coreStatement = Cv.GetString(k, "CoreStatement"),
                            text = Cv.GetString(k, "Text"),
                            pageRange = Cv.GetString(k, "PageRange"),
                            categories = Cv.Items(Cv.Get(k, "Categories")).Select(c => string.Join(" > ", CitaviContext.CategoryPath(c))).ToList(),
                            keywords = Cv.Items(Cv.Get(k, "Keywords")).Select(x => Cv.GetString(x, "Name")).Where(x => x != null).ToList(),
                        }).ToList();

                        var authors = Cv.Items(Cv.Get(r, "Authors"))
                            .Select(a => Cv.GetString(a, "LastName") ?? Cv.GetString(a, "FullName"))
                            .Where(x => !string.IsNullOrWhiteSpace(x))
                            .ToList();

                        refs.Add(new
                        {
                            id = Cv.Get(r, "Id")?.ToString(),
                            shortTitle = Cv.GetString(r, "ShortTitle"),
                            title = Cv.GetString(r, "Title"),
                            year = Cv.GetString(r, "Year") ?? Cv.GetString(r, "YearResolved"),
                            authors,
                            categories = Cv.Items(Cv.Get(r, "Categories")).Select(c => string.Join(" > ", CitaviContext.CategoryPath(c))).ToList(),
                            keywords = Cv.Items(Cv.Get(r, "Keywords")).Select(x => Cv.GetString(x, "Name")).Where(x => x != null).ToList(),
                            @abstract = Cv.GetString(Cv.Get(r, "Abstract"), "Text") ?? Cv.GetString(r, "AbstractText"),
                            notes = Cv.GetString(r, "Notes"),
                            attachments,
                            knowledgeItems,
                        });
                    }

                    return new
                    {
                        projectName = Cv.GetString(ctx.Project, "Name"),
                        fulltextFolder = BridgeConfig.Current?.EffectiveFulltextFolder,
                        references = refs,
                    };
                });
        }
    }
}
