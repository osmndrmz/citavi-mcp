namespace CitaviMcp.AddOn.Mcp.Tools
{
    /// <summary>Tasks on references or the project.</summary>
    internal static class TaskTools
    {
        private static readonly string[] ImportanceValues = { "Low", "Middle", "High" };
        private static readonly string[] StateValues = { "NotStarted", "Started", "Advanced", "Done" };

        public static void Register(ToolRegistry r)
        {
            r.Add("citavi_list_tasks",
                "Tasks of a reference or of the whole project.",
                Schema.Object()
                    .Str("reference_id")
                    .Bool("include_done", defaultValue: false),
                ToolHints.Read,
                (ctx, a) => ctx.Call("tasks.list", new
                {
                    referenceId = P.Str(a, "reference_id"),
                    includeDone = P.Bool(a, "include_done", false),
                }));

            r.Add("citavi_create_task",
                "Creates a task on a reference or in the project.",
                Schema.Object()
                    .Str("name", required: true)
                    .Str("reference_id", "Reference; empty = project task")
                    .Str("due_date", "yyyy-mm-dd")
                    .Str("importance", enumValues: ImportanceValues)
                    .Str("state", enumValues: StateValues)
                    .Str("notes"),
                ToolHints.Write,
                (ctx, a) => ctx.Call("tasks.create", new
                {
                    name = P.Req(a, "name"),
                    referenceId = P.Str(a, "reference_id"),
                    dueDate = P.Str(a, "due_date"),
                    importance = P.Str(a, "importance"),
                    state = P.Str(a, "state"),
                    notes = P.Str(a, "notes"),
                }));

            r.Add("citavi_update_task",
                "Changes a task, e.g. state='Done'.",
                Schema.Object()
                    .Str("task_id", required: true)
                    .Str("name")
                    .Str("due_date")
                    .Str("importance", enumValues: ImportanceValues)
                    .Str("state", enumValues: StateValues)
                    .Str("notes"),
                ToolHints.Write,
                (ctx, a) => ctx.Call("tasks.update", new
                {
                    id = P.Req(a, "task_id"),
                    name = P.Str(a, "name"),
                    dueDate = P.Str(a, "due_date"),
                    importance = P.Str(a, "importance"),
                    state = P.Str(a, "state"),
                    notes = P.Str(a, "notes"),
                }));

            r.Add("citavi_delete_tasks",
                "Deletes tasks.",
                Schema.Object()
                    .StrArray("task_ids", required: true)
                    .Bool("confirm", Schema.ConfirmHelp, defaultValue: false),
                ToolHints.Destroy,
                (ctx, a) => ctx.Call("tasks.delete", new
                {
                    ids = P.StrList(a, "task_ids"),
                    confirm = P.Bool(a, "confirm", false),
                }));
        }
    }
}
