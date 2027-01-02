namespace CitaviMcp.AddOn.Mcp.Tools
{
    /// <summary>
    /// Registers all 99 native MCP tools. One file per functional area.
    /// </summary>
    internal static class ToolCatalog
    {
        public static void RegisterAll(ToolRegistry r)
        {
            ProjectTools.Register(r);
            ReferenceTools.Register(r);
            DuplicateTools.Register(r);
            CategoryTools.Register(r);
            KeywordGroupTools.Register(r);
            KnowledgeTools.Register(r);
            TaskTools.Register(r);
            PdfTools.Register(r);
            FulltextTools.Register(r);
            FileTools.Register(r);
            WordTools.Register(r);
            MergeTools.Register(r);
            MiscTools.Register(r);
            ExtraTools.Register(r);
        }
    }
}
