<#
.SYNOPSIS
    Generates docs\TOOLS.md from CitaviMcp.AddOn.dll via reflection and optionally
    updates the categorized 99-tool summary tables inside README.md.
#>
[CmdletBinding()]
param(
    [string]$DllPath = "",
    [string]$OutPath = "",
    [switch]$UpdateReadme
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$repo = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($DllPath)) {
    $DllPath = Join-Path $repo "addon\src\CitaviMcp.AddOn\bin\Release\net48\CitaviMcp.AddOn.dll"
}
if ([string]::IsNullOrWhiteSpace($OutPath)) {
    $OutPath = Join-Path $repo "docs\TOOLS.md"
}
if (-not (Test-Path -LiteralPath $DllPath)) {
    throw "CitaviMcp.AddOn.dll not found at '$DllPath'. Build CitaviMcp.AddOn first."
}

$newtonsoftCandidates = @(
    (Join-Path (Split-Path -Parent $DllPath) "Newtonsoft.Json.dll"),
    "${env:ProgramFiles(x86)}\Citavi 6\bin\Newtonsoft.Json.dll",
    "${env:ProgramFiles}\Citavi 7\bin\Newtonsoft.Json.dll",
    "${env:ProgramFiles}\Citavi 6\bin\Newtonsoft.Json.dll",
    (Join-Path $repo "addon\tests\CitaviMcp.AddOn.Tests\bin\Release\net48\Newtonsoft.Json.dll")
)
$njPath = $newtonsoftCandidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $njPath) {
    throw "Newtonsoft.Json.dll not found."
}

$njAsm = [System.Reflection.Assembly]::LoadFrom($njPath)
[System.AppDomain]::CurrentDomain.add_AssemblyResolve({
    param($sender, $resolveArgs)
    if ($resolveArgs.Name -like "Newtonsoft.Json,*") { return $njAsm }
    return $null
})
$asm = [System.Reflection.Assembly]::LoadFrom($DllPath)

$regType = $asm.GetType("CitaviMcp.AddOn.Mcp.ToolRegistry", $true)
$catType = $asm.GetType("CitaviMcp.AddOn.Mcp.Tools.ToolCatalog", $true)
$reg = [Activator]::CreateInstance($regType)
$catType.GetMethod("RegisterAll", [System.Reflection.BindingFlags]"Public,NonPublic,Static").Invoke($null, @($reg))

$toolsByName = @{}
$toJsonFlags = [System.Reflection.BindingFlags]"Instance,Public,NonPublic"
foreach ($tool in $regType.GetProperty("All").GetValue($reg)) {
    $j = $tool.GetType().GetMethod("ToJson", $toJsonFlags).Invoke($tool, $null)
    $name = [string]$j["name"]
    $toolsByName[$name] = $j
}

$groups = @(
    [ordered]@{
        Title = "Projects & Status"
        Tools = @("citavi_status", "citavi_list_open_projects", "citavi_open_project", "citavi_select_project", "citavi_create_project")
    },
    [ordered]@{
        Title = "References & Identifiers"
        Tools = @("citavi_list_reference_types", "citavi_search_references", "citavi_get_reference", "citavi_create_reference", "citavi_update_reference", "citavi_import_reference_by_identifier", "citavi_import_reference_by_doi", "citavi_enrich_reference", "citavi_find_incomplete", "citavi_delete_references")
    },
    [ordered]@{
        Title = "Duplicates"
        Tools = @("citavi_find_duplicates", "citavi_merge_duplicates")
    },
    [ordered]@{
        Title = "Categories & Outline"
        Tools = @("citavi_list_categories", "citavi_create_category", "citavi_assign_categories", "citavi_set_categories", "citavi_rename_category", "citavi_move_category", "citavi_reorder_categories", "citavi_sort_categories", "citavi_merge_categories", "citavi_delete_category", "citavi_list_category_contents", "citavi_list_uncategorized")
    },
    [ordered]@{
        Title = "Keywords & Groups"
        Tools = @("citavi_list_keywords", "citavi_assign_keywords", "citavi_keyword_usage", "citavi_list_groups", "citavi_assign_groups", "citavi_rename_keyword_or_group", "citavi_merge_keywords_or_groups", "citavi_delete_keywords_or_groups")
    },
    [ordered]@{
        Title = "Knowledge Items & Thoughts"
        Tools = @("citavi_list_knowledge_items", "citavi_create_knowledge_item", "citavi_update_knowledge_item", "citavi_delete_knowledge_items", "citavi_list_thoughts", "citavi_create_thought")
    },
    [ordered]@{
        Title = "PDFs, Citability & Attachments"
        Tools = @("citavi_get_pdf_text", "citavi_check_citability", "citavi_find_text_in_pdf", "citavi_highlight_in_pdf", "citavi_attach_file", "citavi_list_attachments", "citavi_verify_attachments", "citavi_download_attachments")
    },
    [ordered]@{
        Title = "Fulltext Search & Index"
        Tools = @("citavi_search_fulltext", "citavi_suggest_citations_for_text", "citavi_get_passage", "citavi_index_build", "citavi_index_status", "citavi_index_clear")
    },
    [ordered]@{
        Title = "Word & Word Documents"
        Tools = @("citavi_word_status", "citavi_word_cited_items", "citavi_word_insert", "citavi_word_bibliography", "citavi_docx_inspect", "citavi_docx_audit", "citavi_word_get_selection", "citavi_word_get_outline", "citavi_word_insert_text")
    },
    [ordered]@{
        Title = "Tasks"
        Tools = @("citavi_list_tasks", "citavi_create_task", "citavi_update_task", "citavi_delete_tasks")
    },
    [ordered]@{
        Title = "Knowledge Organizer"
        Tools = @("citavi_list_organizer", "citavi_reorder_knowledge_items", "citavi_add_subheading")
    },
    [ordered]@{
        Title = "Cross-References & Saved Searches"
        Tools = @("citavi_list_reference_links", "citavi_link_references", "citavi_delete_reference_links", "citavi_list_saved_searches", "citavi_save_search", "citavi_delete_saved_searches")
    },
    [ordered]@{
        Title = "Project Lists & Citation Styles"
        Tools = @("citavi_list_entries", "citavi_update_entry", "citavi_merge_entries", "citavi_delete_unused_entries", "citavi_get_citation_style", "citavi_list_citation_styles", "citavi_set_citation_style")
    },
    [ordered]@{
        Title = "Import, Export, Project Merge & API Diagnostics"
        Tools = @("citavi_import_file", "citavi_export_file", "citavi_compare_projects", "citavi_merge_project", "citavi_describe_type", "citavi_find_members", "citavi_inspect_object")
    },
    [ordered]@{
        Title = "Parent Works, Attachment Care, Backup & PDF Markup"
        Tools = @("citavi_set_parent_reference", "citavi_import_pdf_annotations", "citavi_create_backup", "citavi_remove_attachment", "citavi_rename_attachment", "citavi_render_references")
    }
)

$groupedNames = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($g in $groups) {
    foreach ($n in $g.Tools) {
        if (-not $toolsByName.ContainsKey($n)) {
            throw "Grouped tool '$n' in '$($g.Title)' is missing from ToolCatalog."
        }
        if (-not $groupedNames.Add($n)) {
            throw "Tool '$n' is listed in multiple documentation groups."
        }
    }
}
$ungrouped = @($toolsByName.Keys | Where-Object { -not $groupedNames.Contains($_) })
if ($ungrouped.Count -gt 0) {
    throw "Ungrouped tools found in ToolCatalog: $($ungrouped -join ', ')"
}

function Get-GitHubSlug([string]$heading) {
    $s = $heading.ToLowerInvariant()
    $s = [regex]::Replace($s, '[^a-z0-9 _-]', '')
    return $s.Replace(' ', '-')
}

function Get-ModeLabel($annotations) {
    if ($null -ne $annotations["readOnlyHint"] -and [bool]$annotations["readOnlyHint"]) {
        return "Read-only"
    }
    if ($null -ne $annotations["destructiveHint"] -and [bool]$annotations["destructiveHint"]) {
        return "Destructive (confirm=true)"
    }
    if ($null -ne $annotations["openWorldHint"] -and [bool]$annotations["openWorldHint"]) {
        return "Write · Online"
    }
    return "Write"
}

function Escape-MdCell([string]$text) {
    if ([string]::IsNullOrEmpty($text)) { return "" }
    $t = ($text -replace "\r?\n", " ").Trim()
    $t = [regex]::Replace($t, "\s+", " ")
    return $t.Replace("|", "\|")
}

function Format-TypeLabel($prop) {
    $t = [string]$prop["type"]
    if ($t -eq "array") {
        $items = $prop["items"]
        if ($null -ne $items -and $null -ne $items["type"]) {
            return "``$([string]$items['type'])[]``"
        }
        return "``array``"
    }
    return "``$t``"
}

function Format-DefaultValue($val) {
    if ($null -eq $val) { return "—" }
    $token = $val.ToString([Newtonsoft.Json.Formatting]::None)
    if ($val.Type -eq [Newtonsoft.Json.Linq.JTokenType]::Boolean) {
        return "``$($token.ToLowerInvariant())``"
    }
    if ($val.Type -eq [Newtonsoft.Json.Linq.JTokenType]::String) {
        $raw = [string]$val
        if ($raw -eq "") { return '```` (empty)' }
        return "``$raw``"
    }
    return "``$token``"
}

function Format-ParamDescription($prop) {
    $parts = [System.Collections.Generic.List[string]]::new()
    if ($null -ne $prop["description"]) {
        $desc = ([string]$prop["description"]).Trim()
        if ($desc -ne "") { $parts.Add($desc) }
    }
    if ($null -ne $prop["enum"]) {
        $vals = @($prop["enum"] | ForEach-Object { "``$([string]$_)``" })
        if ($vals.Count -gt 0) {
            $parts.Add("Allowed: " + ($vals -join " | ") + ".")
        }
    }
    $hasMin = $null -ne $prop["minimum"]
    $hasMax = $null -ne $prop["maximum"]
    if ($hasMin -and $hasMax) {
        $parts.Add("Range: $([string]$prop['minimum'])..$([string]$prop['maximum']).")
    } elseif ($hasMin) {
        $parts.Add("Minimum: $([string]$prop['minimum']).")
    } elseif ($hasMax) {
        $parts.Add("Maximum: $([string]$prop['maximum']).")
    }
    $combined = ($parts -join " ").Trim()
    if ($combined -eq "") { return "—" }
    return (Escape-MdCell $combined)
}

function Get-FirstSentence([string]$description) {
    $clean = (($description -replace "\r?\n+", " ") -replace "\s+", " ").Trim()
    return (Escape-MdCell $clean)
}

# Build docs/TOOLS.md
$sb = [System.Text.StringBuilder]::new()
[void]$sb.AppendLine("# MCP Tools Reference ($($toolsByName.Count) Tools)")
[void]$sb.AppendLine()
[void]$sb.AppendLine("> Generated directly from ``CitaviMcp.AddOn.dll`` via [``scripts/generate-tools-doc.ps1``](../scripts/generate-tools-doc.ps1). Re-run after adding or modifying any tool.")
[void]$sb.AppendLine()
[void]$sb.AppendLine("## Mode Legend")
[void]$sb.AppendLine()
[void]$sb.AppendLine("| Mode | Behavior |")
[void]$sb.AppendLine("|---|---|")
[void]$sb.AppendLine("| ``Read-only`` | Reads Citavi data or files without modifying the project; safe when ``readOnly: true``. |")
[void]$sb.AppendLine("| ``Write`` | Modifies the open Citavi project cleanly inside the UI thread. |")
[void]$sb.AppendLine("| ``Write · Online`` | Contacts external/cloud services (e.g. Crossref, Citavi identifier lookup, or Citavi Cloud). |")
[void]$sb.AppendLine("| ``Destructive (confirm=true)`` | Deletes or merges entities; blocked unless ``confirm: true`` is explicitly passed after user approval. |")
[void]$sb.AppendLine()
[void]$sb.AppendLine("## Contents")
[void]$sb.AppendLine()

foreach ($g in $groups) {
    $headingText = "$($g.Title) ($($g.Tools.Count))"
    $slug = Get-GitHubSlug $headingText
    [void]$sb.AppendLine("- [$headingText](#$slug)")
}
[void]$sb.AppendLine()

foreach ($g in $groups) {
    [void]$sb.AppendLine("---")
    [void]$sb.AppendLine()
    [void]$sb.AppendLine("## $($g.Title) ($($g.Tools.Count))")
    [void]$sb.AppendLine()

    foreach ($name in $g.Tools) {
        $j = $toolsByName[$name]
        $mode = Get-ModeLabel $j["annotations"]
        $desc = ([string]$j["description"]).Trim() -replace "\r?\n", "`n`n"

        [void]$sb.AppendLine("### ``$name``")
        [void]$sb.AppendLine()
        [void]$sb.AppendLine("**Mode:** ``$mode``")
        [void]$sb.AppendLine()
        [void]$sb.AppendLine($desc)
        [void]$sb.AppendLine()

        $schema = $j["inputSchema"]
        $props = $schema["properties"]
        $reqSet = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        if ($null -ne $schema["required"]) {
            foreach ($r in $schema["required"]) { [void]$reqSet.Add([string]$r) }
        }

        $propList = @()
        if ($null -ne $props) {
            $propList = @($props.Properties())
        }

        if ($propList.Count -eq 0) {
            [void]$sb.AppendLine("_No parameters._")
            [void]$sb.AppendLine()
        } else {
            [void]$sb.AppendLine("| Parameter | Type | Required | Default | Description |")
            [void]$sb.AppendLine("|---|---|---|---|---|")
            foreach ($p in $propList) {
                $pName = $p.Name
                $pObj = $p.Value
                $pType = Format-TypeLabel $pObj
                $pReq = if ($reqSet.Contains($pName)) { "Yes" } else { "No" }
                $pDef = Format-DefaultValue $pObj["default"]
                $pDesc = Format-ParamDescription $pObj
                [void]$sb.AppendLine("| ``$pName`` | $pType | $pReq | $pDef | $pDesc |")
            }
            [void]$sb.AppendLine()
        }
    }
}

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
New-Item -ItemType Directory -Path (Split-Path -Parent $OutPath) -Force | Out-Null
[System.IO.File]::WriteAllText($OutPath, $sb.ToString(), $utf8NoBom)
Write-Host "Generated $OutPath ($($toolsByName.Count) tools across $($groups.Count) groups)"

if ($UpdateReadme) {
    $readmePath = Join-Path $repo "README.md"
    $readme = [System.IO.File]::ReadAllText($readmePath, [System.Text.Encoding]::UTF8)
    $startMarker = "<!-- TOOLS-START -->"
    $endMarker = "<!-- TOOLS-END -->"
    $startIdx = $readme.IndexOf($startMarker, [StringComparison]::Ordinal)
    $endIdx = $readme.IndexOf($endMarker, [StringComparison]::Ordinal)
    if ($startIdx -lt 0 -or $endIdx -lt 0 -or $endIdx -le $startIdx) {
        throw "Markers '$startMarker' / '$endMarker' not found cleanly in $readmePath."
    }

    $rsb = [System.Text.StringBuilder]::new()
    [void]$rsb.AppendLine($startMarker)
    foreach ($g in $groups) {
        [void]$rsb.AppendLine()
        [void]$rsb.AppendLine("### $($g.Title) ($($g.Tools.Count))")
        [void]$rsb.AppendLine()
        [void]$rsb.AppendLine("| Tool | Mode | Description |")
        [void]$rsb.AppendLine("|---|---|---|")
        foreach ($name in $g.Tools) {
            $j = $toolsByName[$name]
            $mode = Get-ModeLabel $j["annotations"]
            $shortDesc = Get-FirstSentence ([string]$j["description"])
            [void]$rsb.AppendLine("| [``$name``](docs/TOOLS.md#$name) | ``$mode`` | $shortDesc |")
        }
    }
    [void]$rsb.AppendLine()
    [void]$rsb.Append($endMarker)

    $before = $readme.Substring(0, $startIdx)
    $after = $readme.Substring($endIdx + $endMarker.Length)
    $updated = $before + $rsb.ToString() + $after
    [System.IO.File]::WriteAllText($readmePath, $updated, $utf8NoBom)
    Write-Host "Updated README.md tool summary tables ($($toolsByName.Count) tools)"
}
