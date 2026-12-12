"""MCP server exposing Citavi to Claude.

Every tool is a thin wrapper around one bridge RPC method (see docs/BRIDGE-PROTOCOL.md).
The heavy lifting happens inside Citavi; this layer adds descriptions, input
validation and a few conveniences such as DOI import.
"""

from __future__ import annotations

from typing import Annotated, Any, Literal

from mcp.server import MCPServer
from mcp.server.mcpserver.exceptions import ToolError
from mcp.types import ToolAnnotations
from pydantic import Field

from . import __version__, bibio, citability, crossref, merge
from .bridge_client import BridgeClient, BridgeError

INSTRUCTIONS = """\
Tools for the project that is currently open in Citavi (reference management).

How to work:
- Before creating a reference, always check with search_references whether the source already exists (avoid duplicates).
- IDs (GUIDs) come from earlier responses; never invent IDs.
- Categories are given as a path, e.g. "Chapter 2 > Methods". Missing categories are created.
- Knowledge item types: direct (verbatim quotation), indirect (paraphrase), summary, comment.
- Quotations from PDFs: create_knowledge_item with highlight_in_pdf=True marks the passage in the PDF and links it,
  just like highlighting in Citavi. For existing knowledge items use highlight_in_pdf.
- Several projects open (e.g. a local and a cloud project)? Choose with list_open_projects/select_project.
- Cloud projects: find PDFs that were uploaded elsewhere with list_attachments(only_missing=True)
  and save them locally with download_attachments.
- Restructuring the category tree: rename_category, move_category, reorder_categories, merge_categories; then
  re-file items with set_categories. Show list_category_contents first.
- Deleting and merging (delete_*, merge_duplicates) only after the user agrees, then confirm=True.
- Taking over another project (e.g. a research assistant's): compare_projects, propose a category mapping and let the
  user approve it, then merge_project with dry_run=True, then dry_run=False.
  Never adopt the source's category structure.
- Adding a reference by identifier: prefer import_reference_by_identifier (DOI, ISBN, PMID, arXiv).
- Responses with "warnings" mean the entry was created, but some fields could not be set.
  Report these warnings to the user.
- The citation rules and the workflow for evaluating a source are listed below and are binding.
"""


def _rules_text() -> str:
    """docs/CITATION-RULES.md is the single source of the citation rules; shipped with the repository."""
    from pathlib import Path

    for candidate in (
        Path(__file__).resolve().parents[3] / "docs" / "CITATION-RULES.md",
        Path(__file__).resolve().parent / "CITATION-RULES.md",
    ):
        if candidate.exists():
            return candidate.read_text(encoding="utf-8")
    return (
        "Citation rules (short version, docs/CITATION-RULES.md not found): quote only the main text, "
        "never the abstract, "
        "never sentences that are themselves backed by another source; find the primary source and cite that instead."
    )


INSTRUCTIONS = INSTRUCTIONS + "\n" + _rules_text()

mcp = MCPServer("citavi", instructions=INSTRUCTIONS, version=__version__)
bridge = BridgeClient()

READ = ToolAnnotations(read_only_hint=True, open_world_hint=False)
WRITE = ToolAnnotations(read_only_hint=False, destructive_hint=False, open_world_hint=False)

CategoryPath = Annotated[str, Field(description='Category path, levels separated by ">", e.g. "Chapter 2 > Methods"')]
Person = Annotated[str, Field(description='"Last name, First name" or "First name Last name"')]


def _call(method: str, timeout: float | None = None, _project: str | None = None, **params: Any) -> Any:
    try:
        return bridge.call(method, timeout=timeout, _project=_project, **params)
    except BridgeError as exc:
        raise ToolError(str(exc)) from exc


# --- Status & discovery -------------------------------------------------------------------------


@mcp.tool(annotations=READ)
def citavi_status() -> dict:
    """Checks the connection to Citavi and returns name, type and size of the active project."""
    return _call("system.ping")


def _projects() -> dict:
    """Bridge >= 0.2 returns {open: [...], known: [...]}; older bridges a plain list of open projects."""
    result = _call("projects.list")
    if isinstance(result, list):
        return {"open": result, "known": []}
    return result or {"open": [], "known": []}


@mcp.tool(annotations=READ)
def list_open_projects() -> dict:
    """Lists the open Citavi projects (open, the active one is marked) and all projects from Citavi's
    project list (known) that can be opened with open_project."""
    return _projects()


@mcp.tool(annotations=WRITE)
def open_project(
    name: Annotated[str, Field(description="Project name as listed under known in list_open_projects")],
) -> dict:
    """Opens a Citavi project (local or cloud) without a click in Citavi and selects it for all following
    tools. Also works when only the start window is open in Citavi."""
    result = _call("projects.open", timeout=240, name=name)
    bridge.project = name
    return {**(result or {}), "selectedProject": name}


@mcp.tool(annotations=WRITE)
def select_project(
    name: Annotated[
        str | None,
        Field(
            description="Project name; empty = always the most recently active Citavi window. "
            "Projects that are not open but are in the project list are opened automatically."
        ),
    ] = None,
) -> dict:
    """Sets which Citavi project all following tools work with."""
    if name:
        projects = _projects()
        open_names = [p.get("name") for p in projects.get("open") or []]
        match = next((n for n in open_names if n and n.lower() == name.lower()), None)
        if match is None:
            known = [p.get("name") for p in projects.get("known") or []]
            match = next((n for n in known if n and n.lower() == name.lower()), None)
            if match is None:
                raise ToolError(
                    f"Project '{name}' is neither open nor in Citavi's project list. "
                    f"Known: {', '.join(n for n in known + open_names if n)}"
                )
            _call("projects.open", timeout=240, name=match)
        name = match
    bridge.project = name or None
    return {"selectedProject": bridge.project or "(active window)"}


@mcp.tool(annotations=READ)
def list_reference_types() -> list:
    """Lists the reference types available in Citavi (for create_reference, field `type`)."""
    return _call("references.types")


# --- References ---------------------------------------------------------------------------------


@mcp.tool(annotations=READ)
def search_references(
    query: Annotated[str | None, Field(description="Search terms (title, author, year, DOI, ISBN, keyword)")] = None,
    category: CategoryPath | None = None,
    limit: Annotated[int, Field(ge=1, le=200)] = 25,
) -> dict:
    """Searches references in the active Citavi project. All search terms must match."""
    return _call("references.search", query=query, categoryPath=[category] if category else None, limit=limit)


@mcp.tool(annotations=READ)
def get_reference(reference_id: str) -> dict:
    """Returns all details of a reference, including categories, keywords and attachments (locations)."""
    return _call("references.get", id=reference_id)


@mcp.tool(annotations=WRITE)
def create_reference(
    title: str,
    reference_type: Annotated[
        str, Field(description="Reference type, e.g. JournalArticle, Book, Contribution")
    ] = "JournalArticle",
    authors: list[Person] | None = None,
    editors: list[Person] | None = None,
    year: str | None = None,
    periodical: Annotated[str | None, Field(description="Periodical (for journal articles)")] = None,
    publishers: list[str] | None = None,
    abstract: str | None = None,
    keywords: list[str] | None = None,
    categories: list[CategoryPath] | None = None,
    fields: Annotated[
        dict[str, str] | None,
        Field(
            description="Further Citavi fields, e.g. {'Doi': '...', 'Volume': '12', 'PageRange': '1-10', "
            "'PlaceOfPublication': 'Aachen', 'Isbn': '...', 'Subtitle': '...'}"
        ),
    ] = None,
) -> dict:
    """Creates a new reference in the active Citavi project. Check for duplicates with search_references first."""
    all_fields = dict(fields or {})
    all_fields["Title"] = title
    if year:
        all_fields["Year"] = year
    return _call(
        "references.create",
        type=reference_type,
        fields=all_fields,
        authors=authors,
        editors=editors,
        periodical=periodical,
        publishers=publishers,
        abstract=abstract,
        keywords=keywords,
        categories=categories,
    )


@mcp.tool(annotations=WRITE)
def update_reference(
    reference_id: str,
    fields: Annotated[
        dict[str, str] | None, Field(description="Citavi fields to change, e.g. {'Year': '2021'}")
    ] = None,
    authors: Annotated[list[Person] | None, Field(description="Replaces the author list completely")] = None,
    editors: Annotated[list[Person] | None, Field(description="Replaces the editor list completely")] = None,
    periodical: str | None = None,
    abstract: str | None = None,
    keywords: Annotated[list[str] | None, Field(description="Are added")] = None,
    categories: Annotated[list[CategoryPath] | None, Field(description="Are added")] = None,
) -> dict:
    """Changes an existing reference."""
    return _call(
        "references.update",
        id=reference_id,
        fields=fields,
        authors=authors,
        editors=editors,
        periodical=periodical,
        abstract=abstract,
        keywords=keywords,
        categories=categories,
    )


@mcp.tool(annotations=ToolAnnotations(read_only_hint=False, destructive_hint=False, open_world_hint=True))
def import_reference_by_doi(
    doi: str,
    categories: list[CategoryPath] | None = None,
    keywords: list[str] | None = None,
    allow_duplicate: bool = False,
) -> dict:
    """Fetches the metadata for a DOI from Crossref and creates the reference in Citavi.

    If the DOI already exists in the project, the existing reference is returned (unless allow_duplicate=True).
    """
    doi = crossref.normalize_doi(doi)
    if not allow_duplicate:
        existing = _call("references.search", query=doi, limit=5)
        for item in existing.get("items", []):
            if (item.get("doi") or "").lower() == doi.lower():
                return {"status": "exists", "reference": item}

    try:
        work = crossref.fetch(doi)
    except Exception as exc:  # network or HTTP problems
        raise ToolError(f"Crossref lookup failed: {exc}") from exc

    types = {t.get("key") for t in _call("references.types") or [] if t.get("key")}
    params = crossref.to_reference_params(work, available_types=types or None)
    if categories:
        params["categories"] = categories
    if keywords:
        params["keywords"] = keywords
    result = _call("references.create", **params)
    return {"status": "created", **result}


# --- Categories & keywords ----------------------------------------------------------------------


@mcp.tool(annotations=READ)
def list_categories() -> list:
    """Returns the project's category system as a tree."""
    return _call("categories.list")


@mcp.tool(annotations=WRITE)
def create_category(path: CategoryPath) -> dict:
    """Creates a category (missing parent categories are created too)."""
    return _call("categories.create", path=path)


@mcp.tool(annotations=WRITE)
def assign_categories(
    categories: list[CategoryPath],
    reference_ids: list[str] | None = None,
    knowledge_item_ids: list[str] | None = None,
    remove: Annotated[bool, Field(description="True = remove the assignment instead of adding it")] = False,
) -> dict:
    """Assigns categories to references and/or knowledge items (or removes the assignment)."""
    return _call(
        "categories.assign",
        categories=categories,
        referenceIds=reference_ids,
        knowledgeItemIds=knowledge_item_ids,
        remove=remove,
    )


@mcp.tool(annotations=READ)
def list_keywords() -> list:
    """Lists all keywords of the project."""
    return _call("keywords.list")


@mcp.tool(annotations=WRITE)
def assign_keywords(
    keywords: list[str],
    reference_ids: list[str] | None = None,
    knowledge_item_ids: list[str] | None = None,
    remove: bool = False,
) -> dict:
    """Assigns keywords to references and/or knowledge items (or removes them)."""
    return _call(
        "keywords.assign",
        keywords=keywords,
        referenceIds=reference_ids,
        knowledgeItemIds=knowledge_item_ids,
        remove=remove,
    )


# --- Knowledge items ----------------------------------------------------------------------------

KnowledgeType = Literal["direct", "indirect", "summary", "comment"]
CITABLE_TYPES = {"direct", "indirect", "summary"}
_PDF_TEXT_CACHE: dict[tuple[str | None, str], list[dict]] = {}


def _pdf_pages(reference_id: str, up_to_page: int | None = None) -> list[dict]:
    """Page texts of a reference's PDF (cached per project and reference for this server process)."""
    key = (bridge.project, reference_id)
    pages = _PDF_TEXT_CACHE.get(key)
    if pages is None or (up_to_page and max((p["page"] for p in pages), default=0) < up_to_page):
        result = _call("pdf.text", timeout=300, referenceId=reference_id)
        pages = result.get("pages", [])
        _PDF_TEXT_CACHE[key] = pages
    return pages


def _check_citability(reference_id: str, passage: str, pdf_page: int | None) -> dict:
    return citability.check(_pdf_pages(reference_id, pdf_page), passage, pdf_page)


@mcp.tool(annotations=READ)
def list_knowledge_items(
    reference_id: str | None = None,
    category: CategoryPath | None = None,
    query: str | None = None,
    limit: Annotated[int, Field(ge=1, le=500)] = 50,
) -> dict:
    """Lists knowledge items (quotations, summaries, comments), optionally filtered."""
    return _call(
        "knowledgeItems.list",
        referenceId=reference_id,
        categoryPath=[category] if category else None,
        query=query,
        limit=limit,
    )


@mcp.tool(annotations=WRITE)
def create_knowledge_item(
    reference_id: str,
    text: str,
    knowledge_type: KnowledgeType = "direct",
    core_statement: Annotated[str | None, Field(description="Core statement (short heading)")] = None,
    page_range: Annotated[str | None, Field(description='Page range, e.g. "12" or "12-14"')] = None,
    categories: list[CategoryPath] | None = None,
    keywords: list[str] | None = None,
    highlight_in_pdf: Annotated[
        bool,
        Field(description="True = highlight the passage in the reference's PDF and link it to the knowledge item"),
    ] = False,
    pdf_search_text: Annotated[
        str | None,
        Field(description="Text to highlight in the PDF if it differs from the quotation text (e.g. when abridged)"),
    ] = None,
    pdf_page: Annotated[int | None, Field(description="Page in the PDF (PDF page number) to narrow the search")] = None,
    groups: list[str] | None = None,
    citability_override: Annotated[
        str | None,
        Field(
            description="Only with the user's explicit approval: reason why a passage flagged as not citable "
            "is created anyway. Otherwise leave empty."
        ),
    ] = None,
) -> dict:
    """Creates a knowledge item for a reference, optionally with a highlight in the PDF (like highlighting in Citavi).

    The citation rules (docs/CITATION-RULES.md) are checked automatically for quotations and summaries
    with a PDF passage: main text only, no abstract, no sentence backed by another source. Violations create nothing.
    Without page_range, the printed page number of the passage is entered.
    """
    search = pdf_search_text or text
    warnings: list[str] = []
    if highlight_in_pdf:
        found = _call("pdf.findText", timeout=180, referenceId=reference_id, text=search, page=pdf_page, limit=1)
        if not found.get("total"):
            raise ToolError(
                "Text not found in the PDF; nothing created. Give a shorter, exact passage (without hyphenation) "
                "as pdf_search_text or set highlight_in_pdf=False."
            )
        hit_page = found["hits"][0]["page"]
        if knowledge_type in CITABLE_TYPES:
            verdict = _check_citability(reference_id, search, hit_page)
            if verdict.get("citable") is False and not citability_override:
                raise ToolError(
                    "Not citable, nothing created: "
                    + " ".join(verdict["violations"])
                    + (
                        f" Citations in the sentence: {'; '.join(verdict['citationsInSentence'])}."
                        if verdict.get("citationsInSentence")
                        else ""
                    )
                    + f' Sentence: "{verdict.get("sentence", "")[:300]}"'
                )
            if verdict.get("citable") is False:
                warnings.append(f"Citation rule deliberately overridden: {citability_override}")
            if not page_range and verdict.get("printedPage"):
                page_range = verdict["printedPage"]
                warnings.append(f"Page range {page_range} taken from the printed page number (PDF page {hit_page}).")
    elif knowledge_type in CITABLE_TYPES:
        warnings.append("Citability not checked automatically (no PDF passage given).")

    created = _call(
        "knowledgeItems.create",
        referenceId=reference_id,
        type=knowledge_type,
        text=text,
        coreStatement=core_statement,
        pageRange=page_range,
        categories=categories,
        keywords=keywords,
        groups=groups,
    )
    if warnings:
        created.setdefault("warnings", []).extend(warnings)
    if highlight_in_pdf:
        ki_id = created["knowledgeItem"]["id"]
        try:
            created["highlight"] = _call(
                "pdf.highlight", timeout=180, knowledgeItemId=ki_id, text=search, page=pdf_page
            )
        except ToolError as exc:
            created.setdefault("warnings", []).append(f"Knowledge item created, highlighting failed: {exc}")
    return created


@mcp.tool(annotations=WRITE)
def highlight_in_pdf(
    knowledge_item_id: str,
    text: Annotated[str | None, Field(description="Text to highlight; empty = text of the knowledge item")] = None,
    page: Annotated[int | None, Field(description="PDF page number to narrow the search")] = None,
    occurrence: Annotated[int, Field(ge=1, description="Which match, if the text occurs several times")] = 1,
    color: Annotated[str | None, Field(description="Color as #RRGGBB, default yellow")] = None,
) -> dict:
    """Highlights the passage of an existing knowledge item in the PDF and links both (like in Citavi)."""
    return _call(
        "pdf.highlight",
        timeout=180,
        knowledgeItemId=knowledge_item_id,
        text=text,
        page=page,
        occurrence=occurrence,
        color=color,
    )


@mcp.tool(annotations=READ)
def find_text_in_pdf(
    reference_id: str,
    text: str,
    page: int | None = None,
    limit: Annotated[int, Field(ge=1, le=100)] = 20,
) -> dict:
    """Searches text in a reference's PDF and returns pages and hits (changes nothing)."""
    return _call("pdf.findText", timeout=180, referenceId=reference_id, text=text, page=page, limit=limit)


@mcp.tool(annotations=WRITE)
def update_knowledge_item(
    knowledge_item_id: str,
    text: str | None = None,
    core_statement: str | None = None,
    page_range: str | None = None,
    categories: Annotated[list[CategoryPath] | None, Field(description="Are added")] = None,
    keywords: Annotated[list[str] | None, Field(description="Are added")] = None,
) -> dict:
    """Changes an existing knowledge item."""
    return _call(
        "knowledgeItems.update",
        id=knowledge_item_id,
        text=text,
        coreStatement=core_statement,
        pageRange=page_range,
        categories=categories,
        keywords=keywords,
    )


# --- Attachments --------------------------------------------------------------------------------


@mcp.tool(annotations=WRITE)
def attach_file(
    reference_id: str,
    path: Annotated[str, Field(description=r"Absolute Windows path, e.g. C:\Users\...\paper.pdf")],
    mode: Annotated[
        Literal["copy", "move", "link"],
        Field(
            description="copy = Citavi copies the file into the project (cloud: uploads it), "
            "move = move it, link = only link it"
        ),
    ] = "copy",
    notes: str | None = None,
) -> dict:
    """Attaches a local file (e.g. a PDF) to a reference."""
    return _call("attachments.add", referenceId=reference_id, path=path, mode=mode, notes=notes)


@mcp.tool(annotations=READ)
def list_attachments(
    reference_ids: list[str] | None = None,
    category: CategoryPath | None = None,
    query: Annotated[str | None, Field(description="Filter on title/short title")] = None,
    only_missing: Annotated[bool, Field(description="Only files that are still missing on this computer")] = False,
    only_pdf: bool = False,
    limit: Annotated[int, Field(ge=1, le=2000)] = 500,
) -> dict:
    """Lists attachments (PDFs, files, links) with their storage: local, cloud, linked or url.

    `availableLocally=false` with storage=cloud means the file exists only in the Citavi Cloud,
    e.g. because it was uploaded from another computer or by another person.
    """
    return _call(
        "attachments.list",
        referenceIds=reference_ids,
        categoryPath=[category] if category else None,
        query=query,
        onlyMissing=only_missing,
        onlyPdf=only_pdf,
        limit=limit,
    )


@mcp.tool(annotations=ToolAnnotations(read_only_hint=False, destructive_hint=False, open_world_hint=True))
def download_attachments(
    reference_ids: list[str] | None = None,
    location_ids: Annotated[
        list[str] | None, Field(description="Individual attachments (locationId from list_attachments)")
    ] = None,
    category: CategoryPath | None = None,
    query: str | None = None,
    target_folder: Annotated[
        str | None,
        Field(
            description=r"Target folder, e.g. C:\Users\...\Thesis\PDFs. Empty = default folder from bridge.json "
            r"(Documents\citavi-mcp\Downloads)"
        ),
    ] = None,
    naming: Annotated[
        Literal["citation", "original"],
        Field(description="citation = 'Author Year - Title.pdf', original = file name as in Citavi"),
    ] = "citation",
    only_pdf: bool = True,
    overwrite: bool = False,
    timeout_seconds: Annotated[int, Field(ge=10, le=3600)] = 300,
    limit: Annotated[int, Field(ge=1, le=1000)] = 200,
) -> dict:
    """Downloads attachments and stores them in a local folder, including from Citavi Cloud projects.

    Citavi downloads cloud files itself with your Citavi login (including files uploaded by other people
    or from other computers); the file is then copied to the target folder.
    Without a selection (no IDs, category or query) all PDFs of the project are downloaded.
    Result per file: downloaded, copied, already_there or not_available (with a note).
    """
    return _call(
        "attachments.download",
        timeout=timeout_seconds + 30,
        referenceIds=reference_ids,
        locationIds=location_ids,
        categoryPath=[category] if category else None,
        query=query,
        targetFolder=target_folder,
        naming=naming,
        onlyPdf=only_pdf,
        overwrite=overwrite,
        timeoutSeconds=timeout_seconds,
        limit=limit,
    )


# --- Citation style -----------------------------------------------------------------------------


@mcp.tool(annotations=READ)
def get_citation_style() -> dict:
    """Returns the project's current citation style."""
    return _call("citationStyle.get")


@mcp.tool(annotations=READ)
def list_citation_styles(
    query: Annotated[str | None, Field(description="Part of the name, e.g. 'DIN' or 'APA'")] = None,
) -> dict:
    """Lists the citation styles Citavi knows (bundled, downloaded, custom)."""
    return _call("citationStyle.list", query=query)


@mcp.tool(annotations=WRITE)
def set_citation_style(
    name: Annotated[str | None, Field(description="Name (or unique part of it) from list_citation_styles")] = None,
    style_id: Annotated[str | None, Field(description="id from list_citation_styles")] = None,
) -> dict:
    """Switches the active project's citation style."""
    if not name and not style_id:
        raise ToolError("Please provide name or style_id.")
    return _call("citationStyle.set", name=name, id=style_id)


# --- Diagnostics --------------------------------------------------------------------------------


@mcp.tool(annotations=READ)
def describe_citavi_type(type_name: Annotated[str, Field(description="e.g. Reference, KnowledgeItem")]) -> dict:
    """Diagnostics: shows properties and methods of a Citavi type (for development and troubleshooting)."""
    return _call("debug.describeType", typeName=type_name)


@mcp.tool(annotations=READ)
def find_citavi_members(pattern: Annotated[str, Field(description="Part of a name, e.g. Download")]) -> dict:
    """Diagnostics: searches all Citavi types for properties/methods containing this name part."""
    return _call("debug.findMembers", pattern=pattern)


@mcp.tool(annotations=READ)
def inspect_citavi_object(
    knowledge_item_id: str | None = None,
    location_id: Annotated[str | None, Field(description="locationId of an attachment from list_attachments")] = None,
    depth: Annotated[int, Field(ge=1, le=5)] = 3,
) -> dict:
    """Diagnostics: shows the internal structure of a knowledge item (including links to PDF highlights)
    or of an attachment (including highlights). Used to develop the PDF highlighting feature."""
    if not knowledge_item_id and not location_id:
        raise ToolError("Please provide knowledge_item_id or location_id.")
    return _call("debug.inspect", knowledgeItemId=knowledge_item_id, locationId=location_id, depth=depth)


# --- Category tree (restructuring the category system) ---------------------------------------------------

DESTRUCTIVE = ToolAnnotations(read_only_hint=False, destructive_hint=True, open_world_hint=False)
Confirm = Annotated[
    bool,
    Field(description="Set to True only after the user has explicitly agreed. Nothing happens without True."),
]


@mcp.tool(annotations=WRITE)
def rename_category(path: CategoryPath, new_name: str) -> dict:
    """Renames a category. Assignments are kept."""
    return _call("categories.rename", path=path, newName=new_name)


@mcp.tool(annotations=WRITE)
def move_category(
    path: CategoryPath,
    new_parent: Annotated[
        str | None,
        Field(description='New parent category as a path; "" = top level; omit = same parent'),
    ] = None,
    after: Annotated[str | None, Field(description="Name of the sibling category to move behind")] = None,
    position: Literal["first", "last"] | None = None,
) -> dict:
    """Moves a category with its subcategories, references and knowledge items to another place in the tree
    (promote/demote, other parent category, order)."""
    return _call("categories.move", path=path, newParent=new_parent, after=after, position=position)


@mcp.tool(annotations=WRITE)
def reorder_categories(
    order: Annotated[list[str], Field(description="Names of the subcategories in the desired order")],
    parent: Annotated[str | None, Field(description="Parent category as a path; empty = top level")] = None,
) -> list:
    """Sets the order of the subcategories (changes the outline numbers)."""
    return _call("categories.reorder", parent=parent, order=order)


@mcp.tool(annotations=WRITE)
def sort_categories(parent: str | None = None, recursive: bool = False) -> list:
    """Sorts subcategories alphabetically."""
    return _call("categories.sort", parent=parent, recursive=recursive)


@mcp.tool(annotations=WRITE)
def merge_categories(source: CategoryPath, target: CategoryPath) -> dict:
    """Merges one category into another: references, knowledge items and subcategories move along,
    the source category disappears."""
    return _call("categories.merge", source=source, target=target)


@mcp.tool(annotations=DESTRUCTIVE)
def delete_category(
    path: CategoryPath,
    merge_into: Annotated[str | None, Field(description="Move the contents into this category first")] = None,
    confirm: Confirm = False,
) -> dict:
    """Deletes a category. References and knowledge items are kept and only lose this category
    (or move to merge_into)."""
    return _call("categories.delete", path=path, mergeInto=merge_into, confirm=confirm)


@mcp.tool(annotations=READ)
def list_category_contents(path: CategoryPath, include_subcategories: bool = False, limit: int = 200) -> dict:
    """References and knowledge items of a category, e.g. before restructuring the category tree."""
    return _call("categories.contents", path=path, includeSubcategories=include_subcategories, limit=limit)


@mcp.tool(annotations=WRITE)
def set_categories(
    categories: list[CategoryPath],
    reference_ids: list[str] | None = None,
    knowledge_item_ids: list[str] | None = None,
) -> dict:
    """Replaces the categories of references/knowledge items (re-filing). Missing categories are created."""
    return _call(
        "categories.set",
        categories=categories,
        referenceIds=reference_ids or [],
        knowledgeItemIds=knowledge_item_ids or [],
    )


@mcp.tool(annotations=READ)
def list_uncategorized(limit: int = 200) -> dict:
    """References and knowledge items without a category."""
    return _call("categories.unassigned", limit=limit)


# --- Groups and keywords ------------------------------------------------------------------------


@mcp.tool(annotations=READ)
def list_groups() -> list:
    """All groups with the number of assigned references and knowledge items."""
    return _call("groups.list")


@mcp.tool(annotations=WRITE)
def assign_groups(
    groups: list[str],
    reference_ids: list[str] | None = None,
    knowledge_item_ids: list[str] | None = None,
    remove: bool = False,
) -> dict:
    """Assigns references/knowledge items to groups (missing groups are created) or removes them (remove=True)."""
    return _call(
        "groups.assign",
        groups=groups,
        referenceIds=reference_ids or [],
        knowledgeItemIds=knowledge_item_ids or [],
        remove=remove,
    )


@mcp.tool(annotations=READ)
def keyword_usage() -> list:
    """All keywords with the number of assigned references and knowledge items."""
    return _call("keywords.usage")


@mcp.tool(annotations=WRITE)
def rename_keyword_or_group(kind: Literal["keyword", "group"], name: str, new_name: str) -> dict:
    """Renames a keyword or a group."""
    return _call(f"{kind}s.rename", name=name, newName=new_name)


@mcp.tool(annotations=WRITE)
def merge_keywords_or_groups(kind: Literal["keyword", "group"], sources: list[str], target: str) -> dict:
    """Merges keywords or groups (assignments move to the target, sources disappear)."""
    return _call(f"{kind}s.merge", sources=sources, target=target)


@mcp.tool(annotations=DESTRUCTIVE)
def delete_keywords_or_groups(kind: Literal["keyword", "group"], names: list[str], confirm: Confirm = False) -> dict:
    """Deletes keywords or groups; the assignments are dropped, references and knowledge items are kept."""
    return _call(f"{kind}s.delete", names=names, confirm=confirm)


# --- Thoughts and tasks -------------------------------------------------------------------------


@mcp.tool(annotations=READ)
def list_thoughts(query: str | None = None, limit: int = 100) -> dict:
    """Thoughts (knowledge items without a reference)."""
    return _call("thoughts.list", query=query, limit=limit)


@mcp.tool(annotations=WRITE)
def create_thought(
    core_statement: str,
    text: str | None = None,
    categories: list[CategoryPath] | None = None,
    keywords: list[str] | None = None,
    groups: list[str] | None = None,
) -> dict:
    """Creates a thought (your own idea without a source)."""
    return _call(
        "thoughts.create",
        coreStatement=core_statement,
        text=text,
        categories=categories,
        keywords=keywords,
        groups=groups,
    )


@mcp.tool(annotations=READ)
def list_tasks(reference_id: str | None = None, include_done: bool = False) -> list:
    """Tasks of a reference or of the whole project."""
    return _call("tasks.list", referenceId=reference_id, includeDone=include_done)


@mcp.tool(annotations=WRITE)
def create_task(
    name: str,
    reference_id: Annotated[str | None, Field(description="Reference; empty = project task")] = None,
    due_date: Annotated[str | None, Field(description="yyyy-mm-dd")] = None,
    importance: Literal["Low", "Middle", "High"] | None = None,
    state: Literal["NotStarted", "Started", "Advanced", "Done"] | None = None,
    notes: str | None = None,
) -> dict:
    """Creates a task on a reference or in the project."""
    return _call(
        "tasks.create",
        name=name,
        referenceId=reference_id,
        dueDate=due_date,
        importance=importance,
        state=state,
        notes=notes,
    )


@mcp.tool(annotations=WRITE)
def update_task(
    task_id: str,
    name: str | None = None,
    due_date: str | None = None,
    importance: Literal["Low", "Middle", "High"] | None = None,
    state: Literal["NotStarted", "Started", "Advanced", "Done"] | None = None,
    notes: str | None = None,
) -> dict:
    """Changes a task, e.g. state='Done'."""
    return _call(
        "tasks.update", id=task_id, name=name, dueDate=due_date, importance=importance, state=state, notes=notes
    )


@mcp.tool(annotations=DESTRUCTIVE)
def delete_tasks(task_ids: list[str], confirm: Confirm = False) -> dict:
    """Deletes tasks."""
    return _call("tasks.delete", ids=task_ids, confirm=confirm)


# --- Import, duplicates, deletion -----------------------------------------------------------------


@mcp.tool(annotations=ToolAnnotations(read_only_hint=False, destructive_hint=False, open_world_hint=True))
def import_reference_by_identifier(
    identifier: Annotated[str, Field(description="DOI, ISBN, PubMed ID or arXiv ID")],
    categories: list[CategoryPath] | None = None,
    keywords: list[str] | None = None,
    groups: list[str] | None = None,
    allow_duplicate: bool = False,
) -> dict:
    """Creates a reference through Citavi's own lookup (like 'ISBN, DOI, other ID' in Citavi).
    Preferred over import_reference_by_doi; an existing DOI/ISBN is recognized."""
    return _call(
        "references.importIdentifier",
        timeout=120,
        identifier=identifier,
        categories=categories,
        keywords=keywords,
        groups=groups,
        allowDuplicate=allow_duplicate,
    )


@mcp.tool(annotations=READ)
def find_duplicates() -> dict:
    """Duplicate check across the whole project: same DOI, ISBN, title+year, and Citavi's own duplicate comparison."""
    return _call("references.duplicates", timeout=120)


@mcp.tool(annotations=DESTRUCTIVE)
def merge_duplicates(
    keep_id: Annotated[
        str, Field(description="Reference to keep (usually the one with more knowledge items/categories)")
    ],
    duplicate_ids: list[str],
    override_data: Annotated[
        bool, Field(description="True: fields of the duplicate overwrite the kept reference")
    ] = False,
    confirm: Confirm = False,
) -> dict:
    """Merges duplicates: knowledge items with PDF highlights, attachments, tasks, categories, keywords,
    groups and fields move to the kept reference; the duplicate is deleted only when everything has arrived."""
    return _call(
        "references.merge",
        timeout=180,
        keepId=keep_id,
        duplicateIds=duplicate_ids,
        overrideData=override_data,
        confirm=confirm,
    )


@mcp.tool(annotations=DESTRUCTIVE)
def delete_references(reference_ids: list[str], confirm: Confirm = False) -> dict:
    """Deletes references together with their knowledge items and attachments from the project."""
    return _call("references.delete", ids=reference_ids, confirm=confirm)


@mcp.tool(annotations=DESTRUCTIVE)
def delete_knowledge_items(
    knowledge_item_ids: list[str], remove_highlights: bool = True, confirm: Confirm = False
) -> dict:
    """Deletes knowledge items or thoughts, optionally together with their PDF highlight."""
    return _call("knowledgeItems.delete", ids=knowledge_item_ids, removeHighlights=remove_highlights, confirm=confirm)


# --- Merging another project (e.g. a research assistant's shared cloud project) ----------------------------


def _ensure_open(name: str) -> None:
    projects = _projects()
    if any((p.get("name") or "").lower() == name.lower() for p in projects.get("open") or []):
        return
    _call("projects.open", timeout=240, name=name)


@mcp.tool(annotations=READ)
def compare_projects(
    source_project: Annotated[
        str, Field(description="Project to take over from (e.g. the shared research assistant project)")
    ],
    target_project: Annotated[str, Field(description="Your own project to merge into")],
) -> dict:
    """Compares two projects before merging: new references, references that already exist (DOI/ISBN/title+year),
    new knowledge items on existing references, categories of the source and category paths of the target.
    Then propose a category mapping (source -> own category) and let the user approve it."""
    return _compare(source_project, target_project)


def _merge_citation_check(source_project: str, by_id: dict, new_refs: list, matched: list) -> dict:
    """Direct quotations are checked against the source PDF; indirect ones are listed for a manual look."""
    violations, to_review = [], []
    items = [(by_id[r["sourceId"]], by_id[r["sourceId"]].get("knowledgeItems", [])) for r in new_refs]
    items += [
        (
            by_id[m["sourceId"]],
            [
                k
                for k in by_id[m["sourceId"]].get("knowledgeItems", [])
                if k["id"] in {n["id"] for n in m["newKnowledgeItems"]}
            ],
        )
        for m in matched
    ]
    for ref, kis in items:
        pages = None
        for ki in kis:
            kind = ki.get("type")
            if kind == "DirectQuotation" and ki.get("text") and ref.get("attachments"):
                if pages is None:
                    try:
                        pages = _call("pdf.text", timeout=300, _project=source_project, referenceId=ref["id"]).get(
                            "pages", []
                        )
                    except ToolError:
                        pages = []
                verdict = citability.check(pages, ki["text"]) if pages else {"citable": None}
                if verdict.get("citable") is False:
                    violations.append(
                        {
                            "shortTitle": ref.get("shortTitle"),
                            "coreStatement": ki.get("coreStatement"),
                            "violations": verdict["violations"],
                            "citations": verdict.get("citationsInSentence"),
                        }
                    )
            elif kind in ("IndirectQuotation", "Summary"):
                to_review.append(
                    {
                        "shortTitle": ref.get("shortTitle"),
                        "coreStatement": ki.get("coreStatement"),
                        "pageRange": ki.get("pageRange"),
                    }
                )
    return {"directQuotationViolations": violations, "indirectToReview": to_review}


def _compare(source_project: str, target_project: str) -> dict:
    _ensure_open(source_project)
    _ensure_open(target_project)
    source = _call("project.export", timeout=300, _project=source_project)
    target = _call("project.export", timeout=300, _project=target_project)
    return merge.compare(source, target)


@mcp.tool(annotations=WRITE)
def merge_project(
    source_project: str,
    target_project: str,
    category_mapping: Annotated[
        dict[str, str | list[str] | None],
        Field(
            description="Source category (path) -> target category/categories in your own project; "
            "None/'' = deliberately omit the category. Missing target categories are created."
        ),
    ],
    reference_ids: Annotated[
        list[str] | None, Field(description="Take over only these source references; empty = all from compare_projects")
    ] = None,
    copy_attachments: bool = True,
    dry_run: Annotated[bool, Field(description="True: only show what would happen")] = True,
) -> dict:
    """Takes over another project into your own: new references completely (knowledge items with PDF highlights, PDFs,
    tasks, keywords, groups); for existing references only the new knowledge items (a missing PDF is
    copied along). Categories are NOT adopted but filed into your own structure via category_mapping.
    Check with dry_run=True first, then run with dry_run=False."""
    plan = _compare(source_project, target_project)
    wanted = set(reference_ids or [])
    new_refs = [r for r in plan["newReferences"] if not wanted or r["sourceId"] in wanted]
    matched = [
        m for m in plan["matchedReferences"] if (not wanted or m["sourceId"] in wanted) and m["newKnowledgeItems"]
    ]

    source = _call("project.export", timeout=300, _project=source_project)
    by_id = {r["id"]: r for r in source.get("references", [])}
    unmapped: set[str] = set()
    report: dict[str, Any] = {
        "dryRun": dry_run,
        "newReferences": [],
        "knowledgeItemsAdded": [],
        "unmappedCategories": [],
    }

    def target_categories(cats: list[str]) -> list[str]:
        mapped, missing = merge.map_categories(cats, category_mapping)
        unmapped.update(missing)
        return mapped

    for item in new_refs:
        ref = by_id[item["sourceId"]]
        ref_cats = target_categories(ref.get("categories", []))
        ki_cats = {ki["id"]: target_categories(ki.get("categories", [])) for ki in ref.get("knowledgeItems", [])}
        entry = {"shortTitle": ref.get("shortTitle"), "categories": ref_cats, "knowledgeItems": len(ki_cats)}
        if not dry_run:
            copied = _call(
                "references.copyToProject",
                timeout=300,
                _project=source_project,
                referenceIds=[ref["id"]],
                targetProject=target_project,
                copyAttachments=copy_attachments,
            )["copied"][0]
            entry["targetId"] = copied["targetId"]
            if ref_cats:
                _call("categories.set", _project=target_project, categories=ref_cats, referenceIds=[copied["targetId"]])
            for pair in copied["knowledgeItems"]:
                cats = ki_cats.get(pair["sourceId"])
                if cats and pair.get("targetId"):
                    _call(
                        "categories.set", _project=target_project, categories=cats, knowledgeItemIds=[pair["targetId"]]
                    )
        report["newReferences"].append(entry)

    for m in matched:
        ki_ids = [ki["id"] for ki in m["newKnowledgeItems"]]
        ki_cats = {ki["id"]: target_categories(ki.get("categories", [])) for ki in m["newKnowledgeItems"]}
        entry = {"shortTitle": m["shortTitle"], "matchedBy": m["matchedBy"], "knowledgeItems": len(ki_ids)}
        if not dry_run:
            copied = _call(
                "knowledgeItems.copyTo",
                timeout=300,
                _project=source_project,
                knowledgeItemIds=ki_ids,
                targetReferenceId=m["targetId"],
                targetProject=target_project,
                copyAttachments=copy_attachments and not m["targetHasAttachment"],
            )
            for pair in copied["knowledgeItems"]:
                cats = ki_cats.get(pair["sourceId"])
                if cats and pair.get("targetId"):
                    _call(
                        "categories.set", _project=target_project, categories=cats, knowledgeItemIds=[pair["targetId"]]
                    )
            entry["report"] = copied["report"]
        report["knowledgeItemsAdded"].append(entry)

    report["citationCheck"] = _merge_citation_check(source_project, by_id, new_refs, matched)
    report["unmappedCategories"] = sorted(unmapped)
    if unmapped:
        report["hint"] = (
            "There was no mapping for these source categories; the items were taken over without them. "
            "Check with list_uncategorized and re-file with set_categories."
        )
    return report


# --- Reading sources and citation rules ----------------------------------------------------------


@mcp.tool(annotations=READ)
def get_pdf_text(
    reference_id: str,
    from_page: Annotated[int, Field(ge=1, description="PDF page")] = 1,
    to_page: Annotated[int, Field(ge=0, description="PDF page, 0 = to the end")] = 0,
) -> dict:
    """Text of a reference's PDF, page by page (PDF page, printed page number if stored in the PDF).
    For reading a source completely once (workflow in docs/CITATION-RULES.md)."""
    return _call("pdf.text", timeout=300, referenceId=reference_id, fromPage=from_page, toPage=to_page)


@mcp.tool(annotations=READ)
def check_citability(
    reference_id: str,
    passage: Annotated[str, Field(description="Exact wording of the passage in the PDF")],
    pdf_page: int | None = None,
) -> dict:
    """Checks a passage against the citation rules: main text instead of abstract/front matter/bibliography, and
    the source's own statement instead of a sentence backed by another source. Returns the sentence, citations found
    (trail to the primary source) and the printed page number."""
    return _check_citability(reference_id, passage, pdf_page)


# --- RIS / BibTeX ---------------------------------------------------------------------------------


@mcp.tool(annotations=WRITE)
def import_file(
    path: Annotated[str, Field(description="Path to a .ris or .bib file")],
    categories: list[CategoryPath] | None = None,
    keywords: list[str] | None = None,
    groups: list[str] | None = None,
    skip_duplicates: Annotated[bool, Field(description="Skip references with the same DOI/ISBN/title+year")] = True,
    dry_run: bool = False,
) -> dict:
    """Imports RIS or BibTeX into the project (authors, editors, periodical, publisher, DOI, ISBN, pages,
    abstract, keywords). Duplicates are skipped; with dry_run only show what would happen."""
    from pathlib import Path

    raw = Path(path).read_bytes()
    try:
        text = raw.decode("utf-8-sig")
    except UnicodeDecodeError:
        text = raw.decode("cp1252")
    types = {t.get("key") for t in _call("references.types") or [] if t.get("key")} or None
    is_bib = path.lower().endswith(".bib") or text.lstrip().startswith("@")
    records = bibio.parse_bibtex(text, types) if is_bib else bibio.parse_ris(text, types)

    existing = {}
    if skip_duplicates:
        export = _call("project.export", timeout=300, includeKnowledgeItems=False)
        for ref in export.get("references", []):
            for key in merge.reference_keys(ref):
                existing[key] = ref
    added, skipped = [], []
    for rec in records:
        probe = {
            "title": rec.get("fields", {}).get("Title"),
            "year": rec.get("fields", {}).get("Year"),
            "doi": rec.get("fields", {}).get("Doi"),
            "isbn": rec.get("fields", {}).get("Isbn"),
        }
        dup = next((existing[k] for k in merge.reference_keys(probe) if k in existing), None)
        if dup:
            skipped.append({"title": probe["title"], "existing": dup.get("shortTitle"), "existingId": dup.get("id")})
            continue
        if dry_run:
            added.append({"title": probe["title"], "type": rec.get("type")})
            continue
        params = dict(rec)
        for name, value in (("categories", categories), ("groups", groups)):
            if value:
                params[name] = value
        if keywords:
            params["keywords"] = list(dict.fromkeys((params.get("keywords") or []) + keywords))
        created = _call("references.create", **params)
        ref = created.get("reference", {})
        added.append({"id": ref.get("id"), "shortTitle": ref.get("shortTitle"), "warnings": created.get("warnings")})
        for k in merge.reference_keys(probe):
            existing[k] = ref
    return {"format": "BibTeX" if is_bib else "RIS", "records": len(records), "added": added, "skipped": skipped}


@mcp.tool(annotations=READ)
def export_file(
    path: str,
    file_format: Literal["ris", "bibtex"] = "ris",
    reference_ids: list[str] | None = None,
    category_path: CategoryPath | None = None,
) -> dict:
    """Exports references as RIS (Citavi's export filter) or BibTeX."""
    if file_format == "ris":
        return _call(
            "references.exportFile",
            timeout=300,
            path=path,
            format="ris",
            referenceIds=reference_ids or [],
            categoryPath=category_path,
        )
    from pathlib import Path

    export = _call("project.export", timeout=300, referenceIds=reference_ids or [], includeKnowledgeItems=False)
    refs = export.get("references", [])
    if category_path:
        refs = [
            r
            for r in refs
            if any(c == category_path or c.startswith(category_path + " > ") for c in r.get("categories", []))
        ]
    Path(path).write_text(bibio.to_bibtex(refs), encoding="utf-8")
    return {"path": path, "format": "BibTeX", "references": len(refs)}


# --- Cross references, knowledge organizer, saved searches, lists, projects -----------------------


@mcp.tool(annotations=READ)
def list_reference_links(reference_id: str) -> list:
    """Cross-references of a reference (points to / is pointed to by)."""
    return _call("links.list", referenceId=reference_id)


@mcp.tool(annotations=WRITE)
def link_references(
    source_id: Annotated[str, Field(description="Reference that points")],
    target_id: Annotated[str, Field(description="Reference that is pointed to")],
    relation: Literal["Neutral", "SomewhatPositive", "Positive", "SomewhatNegative", "Negative"] | None = None,
    notes: str | None = None,
    pages: Annotated[str | None, Field(description="Location in the pointing reference")] = None,
) -> dict:
    """Creates a cross-reference, e.g. when one source cites another (trail to the primary source)."""
    return _call("links.create", sourceId=source_id, targetId=target_id, relation=relation, notes=notes, pages=pages)


@mcp.tool(annotations=DESTRUCTIVE)
def delete_reference_links(link_ids: list[str], confirm: Confirm = False) -> dict:
    """Deletes cross-references."""
    return _call("links.delete", linkIds=link_ids, confirm=confirm)


@mcp.tool(annotations=READ)
def list_organizer(path: CategoryPath) -> list:
    """Knowledge items of a category in knowledge organizer order (with subheadings)."""
    return _call("organizer.list", path=path)


@mcp.tool(annotations=WRITE)
def reorder_knowledge_items(path: CategoryPath, order: list[str]) -> list:
    """Sets the order of knowledge items in a category (line of argument for writing)."""
    return _call("organizer.reorder", path=path, order=order)


@mcp.tool(annotations=WRITE)
def add_subheading(path: CategoryPath, text: str, after_knowledge_item_id: str | None = None) -> dict:
    """Inserts a subheading into a category in the knowledge organizer."""
    return _call("organizer.addSubheading", path=path, text=text, afterKnowledgeItemId=after_knowledge_item_id)


@mcp.tool(annotations=READ)
def list_saved_searches() -> list:
    """Saved searches of the project."""
    return _call("savedSearches.list")


@mcp.tool(annotations=WRITE)
def save_search(name: str, query: str, match_case: bool = False, match_whole_word: bool = False) -> dict:
    """Saves a search (Citavi search syntax) for the user interface."""
    return _call("savedSearches.create", name=name, query=query, matchCase=match_case, matchWholeWord=match_whole_word)


@mcp.tool(annotations=DESTRUCTIVE)
def delete_saved_searches(names: list[str], confirm: Confirm = False) -> dict:
    """Deletes saved searches."""
    return _call("savedSearches.delete", names=names, confirm=confirm)


ListKind = Literal["persons", "periodicals", "publishers", "seriesTitles"]


@mcp.tool(annotations=READ)
def list_entries(kind: ListKind, query: str | None = None, only_unused: bool = False, limit: int = 500) -> list:
    """Persons, periodicals, publishers or series with reference counts (for maintenance and finding duplicates)."""
    return _call("lists.get", kind=kind, query=query, onlyUnused=only_unused, limit=limit)


@mcp.tool(annotations=WRITE)
def update_entry(kind: ListKind, entry_id: str, fields: dict[str, str | None]) -> dict:
    """Corrects a list entry, e.g. {"FirstName": "Johann"} or {"Issn": "0020-7543"}."""
    return _call("lists.update", kind=kind, id=entry_id, fields=fields)


@mcp.tool(annotations=WRITE)
def merge_entries(kind: ListKind, target_id: str, source_ids: list[str]) -> dict:
    """Merges duplicate persons, periodicals, publishers or series (all references then point to the target)."""
    return _call("lists.merge", kind=kind, targetId=target_id, sourceIds=source_ids)


@mcp.tool(annotations=DESTRUCTIVE)
def delete_unused_entries(kind: ListKind, entry_ids: list[str] | None = None, confirm: Confirm = False) -> dict:
    """Deletes list entries that no reference uses."""
    return _call("lists.deleteUnused", kind=kind, ids=entry_ids or [], confirm=confirm)


@mcp.tool(annotations=WRITE)
def create_project(
    name: str,
    project_type: Literal["cloud", "local"] = "cloud",
    folder: Annotated[
        str | None,
        Field(
            description="Only for local: parent folder. "
            "Default is Citavi's project folder (Documents\\Citavi 6\\Projects)."
        ),
    ] = None,
) -> dict:
    """Creates a new Citavi project (default: cloud project) and opens it. Only after asking the user."""
    params = {"name": name, "type": project_type}
    if folder:
        params["folder"] = folder
    result = _call("projects.create", timeout=240, **params)
    bridge.project = name
    return {**(result or {}), "selectedProject": name}


def main() -> None:
    mcp.run()


if __name__ == "__main__":
    main()
