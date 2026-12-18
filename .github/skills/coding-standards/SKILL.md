---
name: coding-standards
description: >-
  WarpEditor C# coding and editing standards. Use when creating or modifying
  source, tests, or WinForms code in this repository. Preserves behavior and
  user edits while applying readable vertical layout, explicit types, named
  arguments, XML documentation, and Designer-safe organization.
---

# WarpEditor coding and editing standards

Apply these rules to new code and the logical units you edit, not as a request
to reformat the entire repository. Read the root `.editorconfig` as well.
Use the project's actual target framework, language version, imports, and
dependencies; do not upgrade them to satisfy a style preference.

## Editing contract

- Inspect the working-tree diff before editing. Preserve the user's changes
  and avoid rewriting unrelated code, generated files, or resources.
- Make the smallest coherent change, including directly affected call sites.
  Style-only work must preserve behavior, evaluation order, resource lifetime,
  exception reporting, and public API.
- Reuse existing helpers and patterns. Keep type safety and nullable annotations;
  do not add broad catches, silent failures, or success-shaped fallbacks.
- Make constructor-only fields `readonly` when they are not reassigned later.
  Do not confuse a readonly reference with an immutable object.
- Validate the changed behavior with the smallest relevant existing build/test
  command. Use non-writing formatter checks; do not run solution-wide cleanup
  over an unrelated dirty tree. Do not commit or push unless requested.
- Validate in source mode (the project-referenced `*.Dev.slnx` against the
  dedicated WARP clone) by default; for direct project commands pass
  `-p:UsePackageDependency=false`. Run package mode (`.\build.cmd -packages`)
  only when package references, packaging or release readiness are affected;
  an unpublished WARP package is a package-mode gap, not a source-mode failure.
- Use the root `.\build.cmd` / `.\build.ps1` for build validation (for example,
  `.\build.cmd -test`). MSBuild operations must explicitly enable the animated
  Terminal Logger and elapsed build times with `--tl:on` (`-tl:on` for
  `dotnet msbuild`), including CI and redirected output. Do not use `auto` or
  disable it with `-ci`, environment variables, or quiet-output workarounds.
  When a targeted direct `dotnet build`, `restore`, `clean`, `test`, `publish`,
  or `msbuild` command is necessary, include the same explicit option.
  Validation must check that every affected MSBuild invocation receives it
  and that build/publish output is streamed, not buffered or hidden; keep
  property-query output captured for parsing.

## Types and construction

- Prefer explicit local types, including primitives, `using` declarations, and
  `foreach` variables. Use target-typed `new(...)` when the destination type is
  clear. Anonymous types and tuple deconstruction may need `var`.
- Prefer collection expressions where supported and semantically equivalent.
  A typed collection can use a spread instead of an incidental `ToArray()`;
  preserve materialization timing, ordering, and the required concrete type.
- Use `is null` / `is not null`, coalescing, and useful pattern matching.
- Keep `_camelCase` instance fields and PascalCase types/members. Omit `this.`
  unless required. Do not rename existing contracts as incidental cleanup.
- Prefer file-scoped namespaces for new C# files. Do not convert an existing
  namespace just because another file uses a different form.

## Readable vertical layout

- Four spaces, Allman braces, no trailing whitespace, final newline. C# and VB
  source use UTF-8 with BOM and CRLF, matching the edited source and WARP.
- Separate logical phases, declarations preceding control flow, completed
  control-flow blocks, and a final result with a blank line. A guard's `return`
  directly follows its opening brace; do not add empty lines mechanically
  inside every block or between every assignment.
- Put expression-bodied member arrows on a new continuation line, even for
  short forwarding properties or methods. Use expression bodies only when the
  body is a single expression. Never change a cached property into a getter
  that allocates or performs work on every access.
- Expand nontrivial calls and constructor arguments to one argument per line.
  Use named arguments for literal-heavy or ambiguous calls. When converting a
  call to named arguments, name every ordinary argument consistently; use the
  actual parameter names and preserve overload resolution. Simple, clear calls
  may remain positional and on one line.
- Wrap long fluent/LINQ chains at member boundaries, with the dot beginning
  each continuation line. Keep the final semicolon on the last call's line.
- Expand nontrivial ternaries with `?` and `:` on separate continuation lines.
  Break compound conditions before `&&` / `||` and indent nested conditions
  to show their grouping without changing parentheses or short-circuit order.
- Expand long assignments and chained assignments rather than hiding several
  state changes on an unreadable line. Keep short related assignments together.
- Put each switch label, action, and `break` on separate lines. Separate case
  bodies with a blank line, but keep stacked labels together.
- Expand nontrivial object/`with` initializers and collection expressions, with
  one member/item per line. Use ordinary four-space continuation indentation,
  not incidental deep alignment copied from a partially edited example.
- Single-statement guards may omit braces, but their statement is on its own
  indented line. Use braces for multiline bodies and nested/ambiguous control
  flow. Do not remove existing braces as unrelated cleanup.

```csharp
private D2DMarkdownEditor Editor
    => _markdown.SourceEditor;

private async Task SaveDocumentAsync(string path)
{
    await _editor.SaveDocumentAsync(
        filePath: path,
        metadataStore: new ApplicationMetadataSidecarStore(path, "WinFormsPads"),
        cancellationToken: _lifetime.Token);

    UpdateTitle();
}
```

## Documentation

- Use multiline XML summaries: opening tag, concise content, closing tag, each
  on its own line. Content starts with two spaces after `///` (one separating
  space plus one XML indentation space).
- Wrap prose at natural boundaries. Document meaningful type/member contracts
  and add `<param>` documentation when useful; do not add comments that merely
  narrate statements. Use `<inheritdoc/>` for inherited contracts.

```csharp
/// <summary>
///  Describes a document request without doing I/O before the UI starts.
/// </summary>
```

## WinForms and generated code

Use [warp-api-decision-guide](../warp-api-decision-guide/SKILL.md) first for WARP
features and [winforms-designer-code](../winforms-designer-code/SKILL.md) for
serialization. Forms/UserControls keep a Designer pair and a parameterless
`InitializeComponent` path; runtime/DI constructors chain to it. Static controls
and serializable properties belong in the Designer, services and runtime
composition do not.

Designer-generated control blocks, comments, sizing, explicit `new Type(...)`,
and `.resx` tray metadata are serializer output, not general C# style examples.
Preserve them; do not convert generated construction to collection expressions
or add XML documentation to generated fields.

## Evidence and enforcement limits

These conventions were derived from the working-tree edits to:

| Source | Evidence |
| --- | --- |
| `src\WarpEditor\FrmMain.cs` | Readonly DI fields; wrapped arrows; named calls; expanded cases, conditions, chains and collections. |
| `src\WarpEditor\FrmMain.Commands.cs` | Phase spacing, expanded ternaries and assignments, multiline single-statement guards and `with` expressions. |
| `src\WarpEditor\StartupDocumentRequest.cs` | Multiline XML summaries and spacing around validation/results. |
| `src\WarpEditor\Program.cs` | Fluent chain ends with the semicolon on its last call. |
| `src\WarpEditor\FrmMain.Designer.cs` and `.resx` | Designer serialization is a separate ownership stream. |

The edits are intentionally incomplete: remaining inline cases, positional
calls, inline summaries, trailing spaces, and unusually deep indentation are
not competing standards to reproduce.

EditorConfig enforces/expresses encoding, whitespace, brace layout, initializer
layout, non-packed statements, and selected Roslyn style preferences. It cannot
enforce arrow placement, argument-per-line layout, naming arguments, ternary or
fluent-chain wrapping, logical blank lines, switch-case separation, XML summary
shape, or behavior-preserving edits. Those remain skill/review rules. There is
no inferred hard line-length limit and no custom analyzer dependency.

The baseline was compared with `D:\git\WARP\.editorconfig` and its existing
`coding-standards` skill. WarpEditor prefers explicit locals even when obvious;
the toolkit's existing apparent-type `var` policy is retained there. Toolkit-only
architecture rules are not imposed on this consuming application's command UI.
