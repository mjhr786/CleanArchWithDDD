# Keeping the docs honest

> Question this answers: *how do we stop documentation from drifting away from the code?*

Documentation that points at files and types is only useful while the files and types exist. Reviews do not catch this reliably, so a test does: the [Docs.Tests](../tests/Docs.Tests/Docs.Tests.csproj) project. It uses xUnit and FluentAssertions only (no new packages) and runs with the rest of `dotnet test`.

## What is checked

| Rule | Test | What fails |
|---|---|---|
| (a) Every relative link in the root `README.md`, `CLAUDE.md` and every `.md` under `docs/` resolves to an existing file or folder | [DocumentationLinkTests.cs](../tests/Docs.Tests/DocumentationLinkTests.cs): `Every_relative_link_resolves_...` | A renamed or deleted file that a doc still links to |
| (a2) A `#heading` anchor in a link to another markdown file exists as a heading there | `Every_heading_anchor_in_a_link_exists_...` | A renamed heading |
| (b1) A double-bracket reference (shown in the conventions below) names an existing **type** | [TypeReferenceTests.cs](../tests/Docs.Tests/TypeReferenceTests.cs): `Every_double_bracket_type_reference_...` | A renamed or removed class that a sentence depends on |
| (b2) A back-ticked fully qualified name rooted in `Ordering.`, `Inventory.` or `Shared.` resolves to a type, a member of a type, a namespace, or a project/assembly name | `Every_backticked_fully_qualified_name_...` | a name that was valid before a folder was deleted |

Plus self-tests that prove the rules *can* fail: the corpus is not empty, link extraction ignores external links and code fences, a missing target is reported, the type catalog accepts real names and rejects invented ones. (Same principle as [RuleSelfTests.cs](../tests/Ordering.Architecture.Tests/RuleSelfTests.cs): a rule nobody has seen fail is not a rule.)

## How it works

1. **Find the repository root** by walking up from the test's output folder until `CleanArchWithDDD.sln` is found ([MarkdownCorpus.cs](../tests/Docs.Tests/MarkdownCorpus.cs)).
2. **Blank out fenced code blocks.** Examples may show a broken link or an invented type on purpose; inside a fence it is not a claim about the repository. Line numbers are preserved, so failures print `file:line`.
3. **Extract** links with a regex for the standard markdown link form (text in square brackets, target in parentheses); ignore `http(s)` and `mailto`; split off the `#anchor`; resolve the target relative to the document; require that the file or folder exists.
4. **Build a catalog** by reflecting over all nine production assemblies (the test project references them): every type's full name (nested types with dots, generic arity stripped), every namespace and its parents, every assembly name, and every member name per type. The folder names under `tests/` are added as known project names.
5. **Resolve each name** against the catalog. A name is accepted if it is a type, a namespace, a project, or `Type.Member` for a real member.

## The conventions to write by

- **Link to real files** with relative paths: `[Order.cs](../src/Ordering.Domain/Orders/Order.cs)`.
- **Use the double-bracket form** when a sentence only makes sense if the type exists and you want the build to guarantee it. The brackets are not rendered specially; they are a marker for the test, and you can still add a link next to it. Example, as it would appear in a document (shown in a code block, which the test skips):

```text
The aggregate root is [[Ordering.Domain.Orders.Order]], see [Order.cs](../src/Ordering.Domain/Orders/Order.cs).
```

- **Back-ticked names under our namespaces are claims.** If you write the full name of the order aggregate between backticks, it must exist.
- **Things that do not exist** (alternatives that were rejected, historical names, hypothetical projects in an exercise) are written in *italics*, never in backticks, so the test does not treat them as claims.
- **Short names** (`Order`, `OutboxProcessor`) are not checked; use links for those.
- Code fences are exempt.

## What it deliberately does not check

- That prose is *correct*: only that what it points at exists. A doc can still describe old behaviour of a method that kept its name. Reviews and the exercises catch that.
- Names without our root namespace, config keys (`Persistence:DatabasePath`), and URLs.
- Anchors into source files (`#L10`).

## Running it

```text
dotnet test tests/Docs.Tests
```

A failure prints every offender as `docs/05-infrastructure/outbox-pattern.md:31 -> ../src/...`, so you can fix them in one pass. Fix the document if the code is right, and the code if the document states a rule the code should follow.

## Common mistakes

- "Fixing" a failing link by deleting the link. Ask whether the doc still says something true.
- Writing a hypothetical name in backticks and then silencing the test. Use italics.
- Letting the docs project reference only some assemblies: a new project must be added to [Docs.Tests.csproj](../tests/Docs.Tests/Docs.Tests.csproj) and to the assembly list in the test.
- Relying on this test instead of re-reading: it proves the *pointers* are valid, not the explanation.

## Exercise for the reader

Rename `OrderPricingPolicy` in the Domain without touching any doc. Which tests fail, and what does the message tell you? Then rename a heading in [docs/README.md](README.md) that another file links to by anchor and predict which test catches it before you run it.

## Related documents

[Cheat sheet](10-cheat-sheet.md) · [Architecture tests](02-architecture/architecture-tests.md) · [Docs index](README.md) · [Exercises](11-exercises.md)
