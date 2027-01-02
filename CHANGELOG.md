# Changelog

All notable changes to this project will be documented in this file.

## [Unreleased]

### Dependencies
- Re-pinned sibling package(s) `FluxCurator` 0.30.0 -> 0.31.0, `FluxCurator.Core` 0.30.0 -> 0.31.0.

## [0.36.0] - 2027-01-01

### Fixed
- **Lists and tables inside a table cell are text, not HTML.** A cell with a list or a table kept their tags and attributes in `MainContent` and the chunks: in
  32 drug labels the median page was 10 % tags and one was 66 %; now none is left and no word is lost. A list is written as lines (`• 10 mg<br>• 20 mg`), a
  table inside a cell as one line per row (`Adults; 10 mg`), and a table that only positions others is taken apart so that the inner ones are Markdown tables.
- **A superscript written as a styled `span` is marked** (`class="Sup"` or `superscript`): `10^9^/L`, where it read `109/L`. Index pages with such tables or superscripts again to have both.

### Changed
- **Breaking (observed output): chunks are cut at better places (FluxCurator 0.29 and 0.30).** A chunk no longer ends inside a word or right after the number of a list item, and an unpaired quote in a Korean text no longer hides the sentence ends after it; an English sentence that ends with a bracket, a quote or `%` ends there. Migration: index pages again to have it.

### Dependencies
- Re-pinned `Microsoft.Playwright` 1.65.1 -> 1.66.1, `HtmlAgilityPack` 1.13.1 -> 1.13.2, `AngleSharp` 1.11.0 -> 1.11.4, `Markdig` 1.6.0 -> 1.8.0, `ReverseMarkdown` 6.3.1 -> 6.5.1. `WebFlux.Playwright` needs its own browser build: run `playwright.ps1 install` again.
- Re-pinned sibling package(s) `FluxCurator` 0.27.0 -> 0.29.0, `FluxCurator.Core` 0.27.0 -> 0.29.0.
- Re-pinned sibling package(s) `FluxCurator` 0.29.0 -> 0.30.0, `FluxCurator.Core` 0.29.0 -> 0.30.0.

## [0.35.0] - 2026-12-29

### Added
- `EnhancedContent.AnalyzedCharacters` says how many characters of the content the summary and the metadata were made from: the first 6,000 (`BasicAiEnhancementService.MaxInputCharacters`).

### Changed
- **Breaking (observed output): the `Smart` strategy, which `Auto` picks for pages with headings, no longer makes a chunk of every short line.** Any line under 100 characters without a full stop was read as a heading, so each table row and list item became a chunk of its own, without the table's header. A heading is a Markdown `#` to `######` or an HTML `h1` to `h6`. A section under `MinChunkSize` is joined with its neighbour, and a heading without text goes with the section after it. Migration: index pages again; set `MinChunkSize = 1` for one chunk per section however short.

### Fixed
- **Breaking (observed output): `Smart` splits a section that is one paragraph larger than `MaxChunkSize`.** It came back whole, however large. Migration: index pages again.
- **A rewrite covers the whole content.** `RewriteAsync` sent the first 6,000 characters to the model and returned their rewrite as if it were all of it; a longer content is now rewritten part by part, so it takes more requests and `EnhancementOptions.TimeoutMs` may need to be longer.

### Dependencies
- FluxCurator 0.25.0 → 0.26.0.
- Re-pinned sibling package(s) `FluxCurator` 0.26.0 -> 0.27.0, `FluxCurator.Core` 0.26.0 -> 0.27.0.

## [0.34.0] - 2026-12-28

### Added
- **`PublicAddresses.Require` keeps an HTTP client of your own to public addresses**, with the check `Http.PublicAddressesOnly` gives the client WebFlux registers. `PublicAddresses.IsRefusal` says whether a request failed because of it.

### Changed
- **Breaking (observed output): `MainContent`, `Text` and `FitMarkdown` hold the page's main text with its title, not everything that is no menu.** Teasers of other articles, site notices and share boxes before and after the article are left out: the element the page marks as its article, or else the box that holds most of its prose, is taken. A page without one main text (an index, a product list, a thread of answers, a page that is mostly a table) is kept as before. Migration: read `RawMarkdown` for the whole page without its navigation, header, footer and ads; index pages again if you compare them with stored ones.

### Fixed
- **A page whose article stands in a box named like a sidebar or a widget, or among many links, is no longer extracted without its article.** A WordPress theme that calls the page's container `penci_sidebar`, and Blogger's `widget Blog`, came back empty or as a cookie notice. The element a page marks as its article (`article`, `itemprop="articleBody"`, `.entry-content`, `.post-body` …) and the boxes around it are now kept whatever their class says; where nothing marks it, the box that holds half or more of the page's text outside links is.
- **Relative links and images follow the page's `<base href>`.** They were resolved against the page's own address, so on a page that declares a base they pointed nowhere.

## [0.33.0] - 2026-12-27

### Added
- **`WebFluxConfiguration.Http.PublicAddressesOnly` (off by default) keeps requests away from loopback, private, link-local and other reserved addresses.** Turn it on when URLs come from users or from a model. The address is checked when the connection is made, so a DNS name that resolves to an internal address and a redirect to one are refused too: `CrawlResult.BlockedAddress`, `ExtractErrorCodes.BlockedAddress`, not retried. The system proxy is not used and Playwright rendering is refused while it is on.

### Changed
- **Breaking (observed output): chunk boundaries change with FluxCurator 0.25.0.** A list or a log without sentence ends is split when it is larger than the maximum chunk size, between lines or words; it could come back as one chunk. An overlap repeats about the overlap size you set, not a whole code block or list. Migration: index pages again if you compare chunks with stored ones.
- **Breaking: a response body over 64 MiB is refused.** It used to be read whole, up to 2 GB. It arrives as `CrawlResult.ResponseTooLarge` / `ExtractErrorCodes.ResponseTooLarge` and is not retried. Migration: set `WebFluxConfiguration.Http.MaxResponseBytes` for larger documents. A robots.txt over the limit disallows the site, as one that cannot be read.
- `DomainRateLimiter.ConfigureFromRobotsTxtAsync` uses the registered HTTP client: it sends the WebFlux User-Agent and keeps the same limits.

### Fixed
- **A `robots.txt` group headed `User-agent: Foo Bar` or `User-agent: Foo/1.0` applies to the crawler `Foo`.** The line was kept whole, so the group was never found and its rules were ignored. `RobotsTxtInfo.Rules` is keyed by the product token.

### Dependencies
- Re-pinned sibling package(s) `FluxCurator` 0.22.0 -> 0.25.0, `FluxCurator.Core` 0.22.0 -> 0.25.0.

## [0.32.1] - 2026-12-22

### Dependencies
- **Security: `YamlDotNet` 18.1.1 -> 18.1.2.** A short YAML document could end the process with a stack overflow that no `catch` can stop (GHSA-r5w3-c3gf-w53h).

## [0.32.0] - 2026-12-15

### Added
- **An extracted page cut by `ExtractOptions.MaxTextLength` now says so, and can be read on.** `ExtractedContent` carries
  `TotalLength`, `Truncated` and `NextOffset`; pass `NextOffset` as the new `ExtractOptions.Offset` to get the next window.
  Windows join back into the whole `MainContent` and never split a surrogate pair. Before, the text was cut with no mark,
  so a reader took the first part for the whole page.
- **`ExtractedContent.FinalUrl`** names the URL the content came from after redirects. **`ExtractOptions.CrossHostRedirect`**
  (`CrossHostRedirectPolicy.Follow` by default, or `Report`): with `Report`, a page reached on a different host is not
  extracted; the call throws `WebExtractionException` with the new `ExtractErrorCodes.RedirectedToOtherHost` and the new
  `WebExtractionException.FinalUrl`.

### Fixed
- **A cached extraction no longer answers a later call with an earlier call's cut or dropped fields.** The cache key was
  the URL and format only, and the cached object was the shaped result: a call with a small `MaxTextLength`, or with
  `IncludeImages` / `IncludeMetadata` off, made every later call within the cache lifetime get that short text or those
  empty fields, and a dynamically rendered page and a static one shared an entry. The cache now holds the whole page per
  format and rendering mode, and each call shapes its own copy.

### Changed
- **Built with the .NET 11 SDK; the packages still target `net10.0`.** The rewrites its analyzers asked for change no behaviour: count and length checks instead of `Any()` on collections.
- **`EvaluateQuality` judges the whole page, not the `MaxTextLength` window.** A cut result used to be scored on the cut
  text; the score now describes the page and is the same for every window.
- **Breaking**: **`ExtractOptions.RemoveBoilerplate = false` now has an effect.** Nothing read it before, so every call
  got the text-density-filtered page whatever it was set to. False now makes `MainContent` and `Text` the cleaned page
  before that filter (the `RawMarkdown` text; page-level navigation, headers and footers are still removed by the HTML
  cleaner), which is longer. Migration: a caller that set `false` and wants the old text sets `true` (the default).
- **Breaking**: `ExtractOptions.MaxTextLength` below 1 and a negative `Offset` are rejected with `ArgumentException`
  before any request. Before, `0` returned empty content and a negative value failed as `ExtractErrorCodes.Unknown`.
  Migration: leave `MaxTextLength` null for no limit.

### Dependencies
- Re-pinned third-party packages: `Microsoft.Extensions.Caching.Abstractions` 11.0.0 -> 11.0.1, `Microsoft.Extensions.Caching.Memory` 11.0.0 -> 11.0.1, `Microsoft.Extensions.Configuration` 11.0.0 -> 11.0.1, `Microsoft.Extensions.Configuration.Abstractions` 11.0.0 -> 11.0.1, `Microsoft.Extensions.Configuration.Binder` 11.0.0 -> 11.0.1, `Microsoft.Extensions.DependencyInjection` 11.0.0 -> 11.0.1, `Microsoft.Extensions.DependencyInjection.Abstractions` 11.0.0 -> 11.0.1, `Microsoft.Extensions.Http` 11.0.0 -> 11.0.1, `Microsoft.Extensions.Logging` 11.0.0 -> 11.0.1, `Microsoft.Extensions.Logging.Abstractions` 11.0.0 -> 11.0.1, `YamlDotNet` 18.1.0 -> 18.1.1.
- Re-pinned sibling package(s) `FluxCurator` 0.21.0 -> 0.22.0, `FluxCurator.Core` 0.21.0 -> 0.22.0.

## [0.31.0] - 2026-12-02

### Dependencies
- Re-pinned third-party packages: `AngleSharp` 1.10.5 -> 1.11.0, `ReverseMarkdown` 6.3.0 -> 6.3.1.
- **Breaking: the `Microsoft.Extensions.*` 11 line.** Re-pinned `Microsoft.Extensions.Caching.Abstractions` 10.0.14 -> 11.0.0, `Microsoft.Extensions.Caching.Memory` 10.0.14 -> 11.0.0, `Microsoft.Extensions.Configuration` 10.0.14 -> 11.0.0, `Microsoft.Extensions.Configuration.Abstractions` 10.0.14 -> 11.0.0, `Microsoft.Extensions.Configuration.Binder` 10.0.14 -> 11.0.0, `Microsoft.Extensions.DependencyInjection` 10.0.14 -> 11.0.0, `Microsoft.Extensions.DependencyInjection.Abstractions` 10.0.14 -> 11.0.0, `Microsoft.Extensions.Http` 10.0.14 -> 11.0.0, `Microsoft.Extensions.Logging` 10.0.14 -> 11.0.0, `Microsoft.Extensions.Logging.Abstractions` 10.0.14 -> 11.0.0. The packages keep their `net10.0` target; on a .NET 10 runtime an app now loads the 11.0 builds of `System.Text.Json`, `System.Diagnostics.DiagnosticSource` and the other packages these depend on, app-local over the runtime's own. Migration: a consumer that pins any of these at 10.x directly gets NU1605 on restore - move those pins to 11.0.0 in the same change.
- Re-pinned sibling package(s) `FluxCurator` 0.20.0 -> 0.21.0, `FluxCurator.Core` 0.20.0 -> 0.21.0.

## [0.30.0] - 2026-11-23

### Fixed
- **Breaking by observation: a fenced code block is no longer read as headings and no longer cut into sections.** A page with a shell snippet in a `<pre>` block listed every `# comment` line of the snippet in `ExtractedContent.Headings` (`HtmlToMarkdownExtractor`), and the `Smart` chunking strategy treated each short line of a code block, and the fence line itself, as the start of a new section, so a block came out as several chunks, one of them a lone `` ``` ``. Lines of a fenced block (backtick or tilde fence, a longer fence holding a shorter one, an unclosed fence running to the end) are now code: they are neither headings nor section seams. `BasicContentExtractor` reads fences by the same rule, so a fence shown inside a longer fence no longer ends the block early. The HTML extractor's collapse of blank-line runs no longer applies inside a code block: a `<pre>` block keeps its blank lines (three in a row used to become one). Stored headings and chunk boundaries of pages with code blocks change: re-crawl and re-chunk them.

### Dependencies
- Re-pinned third-party packages: `AngleSharp` 1.10.0 -> 1.10.1.
- Re-pinned sibling package(s) `FluxCurator` 0.19.0 -> 0.20.0, `FluxCurator.Core` 0.19.0 -> 0.20.0.
- Re-pinned third-party packages: `AngleSharp` 1.10.1 -> 1.10.5.
- Re-pinned third-party packages: `Microsoft.Playwright` 1.64.1 -> 1.65.1. Per the vendor's release notes, Playwright for .NET 1.65 bundles Node.js 26 instead of 24, and on Linux Node.js 26 needs the `libatomic1` library - install it where `WebFlux.Playwright` runs on Linux.

## [0.29.0] - 2026-11-09

### Fixed
- **Breaking by observation: a robots.txt group that names no rule no longer sends its agent to the `*` group.** `User-agent: MyBot` with only an empty `Disallow:` is a real group that allows everything (RFC 9309 section 2.2.1), but the crawler read it as "no group" and applied the `*` rules, so a site that had cleared the crawler by name found it blocked. `RobotsTxtInfo.Rules` now has an entry, with no paths, for every product token a group names.
- **Breaking by observation: robots.txt patterns and paths are compared percent-encoding normalised** (RFC 9309 section 2.2.2). The pattern `/foo/%62%61%7A` now matches `/foo/baz`, a non-ASCII pattern (`/é`) matches the escaped path the crawler requests, and an escaped reserved character (`%2F`, `%2A`) stays an escape instead of acting as a slash or a wildcard. The most specific rule is picked by the octet length of the normalised pattern. A site that wrote such patterns now blocks (or allows) the paths it meant to.

- **Breaking by observation: HTML extraction no longer removes a page's own content.** The cleaner dropped a `header`, `footer` or `aside` even when it sat inside the `article` (the article's title block and its "Warning:" callouts vanished), and its `id`/`class` patterns matched anywhere in a name: `id="cookie-faq"` on a `<main>`, `<body class="modal-open">`, a wrapper `class="modal-layout"`, `id="ad-hoc-queries"`, `class="modality-table"` and `class="menu"` inside an article each removed the content (the first three left the page empty). A link-only list inside an `article`/`main` (an API index, a list of references) was removed by the link-density filter, and a `main` made mostly of links was removed whole. Now `header`/`footer` inside `article` or `main` and `aside` inside `article` are kept (page-level ones are still removed), ambiguous names (`cookie`, `modal`, `popup`, `overlay`, `ad-slot`/`ad-<number>`, `menu`, `widget`) are matched as whole words and only outside `article`/`main`, never on an element that holds most of the page's text, and no selector removes `body`, `html` or a container of `main`; the density filter leaves link lists inside `article`/`main` alone unless their class or id says navigation. Stored text of such pages changes: re-crawl and re-index them.
- **Breaking by observation: HTML extraction stops writing junk into `Text` and `ImageUrls`.** A lazy-loaded image (`data-src`, `data-original`, `data-lazy-src` …, or a `data:` placeholder in `src`) is read from its real address instead of becoming `![alt]()`; an image with no usable address at all becomes its alt text; `ImageUrls` is read per image (an empty `()` or a markdown title no longer swallows the neighbouring image, and `data:` URIs are not listed). `<a>` without a usable `href` (none, empty, `#`, `javascript:`) is unwrapped to its text instead of `[text]()`. Elements hidden by `hidden`, `display:none` or `visibility:hidden` are no longer extracted, and `select`/`datalist` options no longer fuse into the text (`SmallMediumLarge`). Titles collapse whitespace runs; zero-width space, soft hyphen, BOM and word joiner are dropped from the text (ZWNJ and ZWJ stay); markdown line endings are `\n` on every OS (they followed `Environment.NewLine`, so Windows stored `\r\n` and the blank-line collapse never matched there). Stored text of affected pages changes: re-crawl and re-index.
- **`BasicContentExtractor` keeps the structure of what it reads.** Its HTML path (also the pipeline's fallback when the Markdown conversion throws) fused every block into one run (`<p>Line one<br>Line two</p><p>Next</p>` became `Line oneLine twoNext`, `<td>k</td><td>v</td>` became `kv`) and included `<script>`/`<style>` text; it now writes one line per block or `<br>`, cells on one line, and no script or style text, and collapses whitespace in the title. `ExtractFromMarkdownAsync` reports the front-matter `title:` (else the first `# ` heading, else the first heading) as `Title` instead of the placeholder `Markdown Content` and fills `Headings` (fenced `#` lines and indented code are not headings); the text itself is unchanged. `ExtractAutoAsync` recognises a content type with parameters (`text/html; charset=utf-8`) and `text/x-markdown`; before, such a value was read as plain text. A Markdown page with no heading keeps the placeholder title.
- **`MetadataExtractor` reads what ordinary pages carry and no longer throws on what they contain.** `Basic.Language` now comes from `<html lang>` (then `xml:lang`, then `<meta name="language">`) - the old code looked for the attribute on the document root node, which never has it, so only the rare `<meta>` form worked. Title, description and keywords are HTML-entity decoded (`Tom &amp; Jerry` stays `Tom & Jerry`, it used to be stored escaped) and the title's whitespace collapses. `rel="Canonical"` is matched case-insensitively and a relative canonical URL is resolved against the page URL. Open Graph tags written with `name=` instead of `property=` are read (the `property` form wins when both exist). JSON-LD is read in all three shapes it is published in - a single object, an array of objects, and an `@graph` - with `@type` as a string or an array; an array root or an array-valued `@type` used to make `ExtractMetadataAsync` throw `InvalidOperationException` for the whole page, and an `@graph` yielded no typed entities. The first entity of each kind wins, `MainEntityType` prefers an article over a product over software over the rest, and one malformed entity no longer hides the others. `Basic.Language`, `Basic.CanonicalUrl`, the decoded strings and `SchemaOrg.*` change for such pages: re-extract rather than diff.
- **Breaking by observation: the crawler discovers links with an HTML parser instead of a regular expression.** `BaseCrawler.ExtractLinks` (what every crawl strategy follows) now finds `href=/about` written without quotes (minified HTML), decodes `&amp;` in query strings (`?a=1&amp;b=2` was followed literally and fetched a different URL), resolves relative links against `<base href>`, and no longer takes a link from an HTML comment, a script string, escaped code in text, `data-href` or `xlink:href`. `<area href>` stays a link; of the `<link>` elements only `rel="next"`, `"prev"` and `"previous"` are links (pagination) - stylesheets, icons, manifests, feeds, canonical and alternate-language links are no longer reported in `CrawlResult.DiscoveredLinks` and no longer count against `MaxPages`/`MaxDepth`. Pages that used to be missed (unquoted links) are now crawled; a crawl may therefore return a different set of pages than before.
- **Breaking by observation: a language nobody declared is no longer reported or applied as Korean.** `ChunkingOptions.Language` now defaults to empty, which lets FluxCurator detect the language of the text; it used to default to `"ko"` and the chunker took that as the caller's choice, so English pages were cut with the Korean sentence-boundary profile (an abbreviation such as `D.C.` or `no.` ended a sentence and a chunk). `WebContent.Metadata.Language` of a crawled page is the language the page declares (`<html lang>`, `xml:lang`, `<meta name="language">`) or `null`; it used to be `"ko"` for every page. A Markdown document without a front-matter `language` reports `null` instead of `"ko"`. Chunk boundaries of non-Korean pages that were chunked with the default options, and any stored `Language` of crawled pages, change: re-chunk, re-index, or set `ChunkingOptions.Language` to keep the old value.

### Removed
- **`Polly.Extensions.Http` is no longer a dependency**: nothing in WebFlux used it, and the package has been deprecated on nuget.org since 2019 (its replacement is `Microsoft.Extensions.Http.Resilience`). `Polly` itself stays - the resilience service uses it. Consumers that took `Polly.Extensions.Http` transitively through WebFlux and call `HttpPolicyExtensions` must reference it themselves.

### Dependencies
- Re-pinned third-party packages: `Markdig` 1.5.0 -> 1.5.1, `Polly` 8.8.1 -> 8.9.0.
- Re-pinned third-party packages: `AngleSharp` 1.8.6 -> 1.9.0.
- Re-pinned third-party packages: `AngleSharp` 1.9.0 -> 1.9.1.
- Re-pinned third-party packages: `AngleSharp` 1.9.1 -> 1.10.0, `Markdig` 1.5.1 -> 1.6.0.
- Re-pinned third-party packages: `Polly` 8.9.0 -> 8.9.1.

- Re-pinned third-party packages: 12 .NET servicing pins (Microsoft.Extensions) 10.0.13 -> 10.0.14 (the 10.0.14 security servicing release); `Microsoft.SourceLink.GitHub` 10.0.402 -> 10.0.403; `AngleSharp` 1.8.5 -> 1.8.6; `Markdig` 1.4.2 -> 1.5.0; `Polly` 8.8.0 -> 8.8.1.

## [0.28.0] - 2026-10-26

### Changed
- **Breaking** (behaviour): `IContentQualityEvaluator.EstimateTokenCount` comes from FluxCurator's per-character-kind estimate (o200k_base ratios) instead of a local
  rule — Korean text counts about 2.5× more tokens than before (it was read near English), English about the same. No code change;
  limits compared with these counts are reached sooner on Korean text.

### Dependencies
- `FluxCurator` / `FluxCurator.Core` 0.18.1 -> 0.19.0 (its per-character-kind token estimate).
- `AngleSharp` 1.5.2 -> 1.8.5, `HtmlAgilityPack` 1.12.4 -> 1.13.1, `Markdig` 1.2.0 -> 1.4.2, `Microsoft.Playwright` 1.59.0 -> 1.64.1 (`WebFlux.Playwright`: run its `playwright.ps1 install` again after the update), `Polly` 8.6.6 -> 8.8.0, `ReverseMarkdown` 6.2.1 -> 6.3.0.

## [0.27.0] - 2026-10-23

### Removed
- **Breaking: `ITokenCountService` is gone.** WebFlux never implemented or registered it, and the only reader — the Auto chunking
  strategy's token-efficiency term — used a fixed 0.8 whenever it was absent, which is what every caller got. Auto strategy scores are
  unchanged. Migration: drop your implementation and its registration; `AutoChunkingStrategy` no longer takes the parameter.

### Fixed
- **`MarkdownQuote.Level` reports how deeply a quote is nested** (1 for a top-level quote, 2 for a quote inside a quote …).
  It was always 1.

### Dependencies
- Re-pinned sibling package(s) `FluxCurator` 0.14.0 -> 0.15.0, `FluxCurator.Core` 0.14.0 -> 0.15.0.
- Re-pinned sibling package(s) `FluxCurator` 0.15.0 -> 0.16.0, `FluxCurator.Core` 0.15.0 -> 0.16.0.
- Re-pinned sibling package(s) `FluxCurator` 0.16.0 -> 0.17.0, `FluxCurator.Core` 0.16.0 -> 0.17.0.
- .NET runtime packages 10.0.12 -> 10.0.13 (the 10.0 servicing band; `Microsoft.Extensions.*` and their siblings move together).
- Re-pinned sibling package(s) `FluxCurator` 0.17.0 -> 0.18.0, `FluxCurator.Core` 0.17.0 -> 0.18.0.
- Re-pinned sibling package(s) `FluxCurator` 0.18.0 -> 0.18.1, `FluxCurator.Core` 0.18.0 -> 0.18.1.

## [0.26.1] - 2026-10-13

### Fixed
- **A streaming method stops at the caller's cancellation.** `ExtractBatchStreamAsync`, the crawl and processing streams
  and the crawler's stream read their results through a channel, and the channel's reader looks at the token only while it
  waits. When the producer had run ahead, every result it had buffered still came after the caller cancelled (a caller that
  cancelled at the fifth of 100 extractions received all 100), and the cancellation surfaced only after them. Now no
  result follows the cancellation.

### Documentation
- **`docs/INTERFACES.md` matches the library, and every C# example in `docs/` is compiled by the tests.**
  - The «Error Handling» example caught `CrawlException`, `ExtractionException` and `ChunkingException`, none of which
    exists. It now shows `WebExtractionException` and its `ErrorCode` (`ExtractErrorCodes`), and says that cancellation
    and batch extraction report failures differently.
  - The `IEnrichedChunk` and `ISourceMetadata` listings showed members the `Flux.Abstractions` interfaces do not have.
    They are now copied from the interfaces, with their namespace.
  - The `WebContentChunk` listing now names every member it leaves out.
  - The `ChunkingOptions` listing showed `Strategy` as a string, an `OverlapSize` the type does not have, and two wrong
    defaults. It now matches the class (`ChunkingStrategyType Strategy`, `ChunkOverlap`, and the semantic, header and
    language settings). `ICrawler.IsUrlAllowedAsync` now shows its `CancellationToken`.
  - The type listings are now checked member by member against the real types.

## [0.26.0] - 2026-10-11

### Removed
- **Breaking: the unregistered document-metadata extractor and the resilience presets are gone** —
  `IWebDocumentMetadataExtractor`, `WebDocumentMetadataExtractor`, `WebDocumentMetadata`, `LanguageDetectionMethod`,
  `SiteContext`, `ContentAnalysis` (crawl metadata comes from the registered `IMetadataExtractor`), and `PredefinedResiliencePolicies` (presets
  for calls nothing makes). Migration: use `IMetadataExtractor`; build a `ResiliencePolicy`/`HttpResiliencePolicy` yourself.

### Changed
- **The nuget.org «Release Notes» of every package link to the GitHub release of its version**, whose notes are this CHANGELOG's section for that version.

## [0.25.0] - 2026-10-11

### Changed
- **The packages from this repository depend on each other at exactly the same version** (`[x.y.z]`), not a floor.
  A consumer that moves one of them while a family member it depends on resolves at an older version now gets restore warning NU1608 naming
  the pair (an error where warnings are errors) — before, the mixed versions restored silently and could fail at run time.
  A member that reaches you only through another package's floor is not covered: pin every member you load and move them together.

### Fixed
- **Breaking: a cancelled site crawl throws `OperationCanceledException`.** `CrawlWebsiteAsync` (breadth-first and
  depth-first crawlers) ended the enumeration quietly when the caller cancelled, so `await foreach` completed as if the site
  had been crawled. Migration: catch `OperationCanceledException` where you cancel a crawl.

### Removed
- **Breaking — `BaseContentExtractor` and `ExtractionConfiguration`.** The base class declared every `IContentExtractor` method
  abstract and added its own `ExtractAsync(WebContent, ExtractionConfiguration)` pipeline that WebFlux never calls, so a
  subclass's preprocessing, postprocessing and configuration never ran. Nothing derived from it. Migration: implement
  `IContentExtractor` directly and register it keyed by content type, as the built-in extractors are.
- **Breaking — `AutoChunkingConfiguration` and the scoring types around it (`StrategyScore`, `ScoreComponent`, `ScoreWeights`,
  `ContentAnalysisMetadata`, `ContentQualityMetrics`, `StructuralComplexity`) are internal.** `AutoChunkingStrategy` created its
  own configuration, so no caller could set any of it; its `HighComplexityThreshold` / `MediumComplexityThreshold` were never
  read and are removed. Migration: delete the reference.

## [0.24.0] - 2026-10-10

### Fixed
- **A WebFlux chunk now says which page it came from.** `IEnrichedChunk.Source` threw `InvalidOperationException` on every
  chunk, because no chunking path set it, so a consumer of the `IEnrichedChunk` contract (a contextual-header generator, a
  chunk classifier) failed on WebFlux chunks. The processor now sets `Source` on every chunk it returns: the page URL as id,
  the title, language, author, keywords, word count and the page's chunk count. A chunk made by running a strategy directly
  reads its own `SourceUrl` and `Metadata` instead of throwing. `WebContentChunk.Source` is settable.

### Removed
- **Breaking** — **`WebFlux.Core.Models.LinkType`, `WebFlux.Core.Models.RelationshipType` and `WebFlux.Core.Models.SystemMetrics`
  are gone.** Nothing used them: no WebFlux API returned, accepted or set a value of these types. Migration: delete the
  reference. `WebFlux.Core.Interfaces.SystemMetrics`, the one `PerformanceStatistics.SystemMetrics` returns, is unchanged.

## [0.23.0] - 2026-10-08

### Removed
- **Breaking** — **`ITextEmbeddingService` is gone; semantic chunking uses FluxCurator's `IEmbedder`.** Nothing in WebFlux read
  `ITextEmbeddingService`: chunking runs on FluxCurator, whose chunker factory reads `FluxCurator.Core.Core.IEmbedder` from the
  container, so an embedder registered under the WebFlux interface never reached semantic chunking. The two-argument
  `AddWebFluxAIServices<TTextCompletion, TTextEmbedding>()` is removed with it. Migration: implement `IEmbedder` and register it
  as a singleton (`services.AddSingleton<IEmbedder, MyEmbedder>()`); `AddWebFluxAIServices<TTextCompletion>()` is unchanged.
- **Breaking** — **`IChunkingStrategyFactory` and `ChunkingStrategyFactory` are gone** (with `StrategyInfo`, `PerformanceInfo` and
  `ConfigurationOption`). The processor resolves strategies from the keyed `IChunkingStrategy` registrations `AddWebFlux()`
  makes; the factory kept a second, hand-written list. Migration: resolve `provider.GetRequiredKeyedService<IChunkingStrategy>(name)`;
  the names are `IWebContentProcessor.GetAvailableChunkingStrategies()`.

## [0.22.4] - 2026-10-07

### Changed
- Re-pinned sibling package(s) `FluxCurator` 0.13.0 -> 0.14.0, `FluxCurator.Core` 0.13.0 -> 0.14.0. No source changes.

## [0.22.3] - 2026-10-07

### Changed
- Re-pinned sibling package(s) `FluxCurator` 0.12.0 -> 0.13.0, `FluxCurator.Core` 0.12.0 -> 0.13.0. No source changes.

## [0.22.2] - 2026-10-06

### Changed
- Re-pinned sibling package(s) `FluxCurator` 0.11.0 -> 0.12.0, `FluxCurator.Core` 0.11.0 -> 0.12.0. No source changes.

## [0.22.1] - 2026-10-06

### Changed
- Re-pinned sibling package(s) `FluxCurator` 0.10.4 -> 0.11.0, `FluxCurator.Core` 0.10.4 -> 0.11.0. No source changes.

## [0.22.0] - 2026-10-06

### Removed
- **Breaking: public types that nothing used are removed.** No code path in this library constructed, returned or accepted them, and no implementation existed where they were interfaces. Code that never named them is unaffected; code that did can delete the reference - there was no behaviour behind it.
  Removed: `AnalyzedContent` (with `ContentSection`, `TableData`, `ImageData`, `StructureInfo`, `AnalysisMetrics`), the site metadata models `ReadmeMetadata`, `ConfigMetadata`, `HumansMetadata`, `SecurityMetadata`, `AdsMetadata`, `BingSiteAuthMetadata`, `OpenApiMetadata`, `SchemaMetadata`, `WellKnownMetadata` (with `TeamMember`, `SiteInfo`, `BingUser`, `OpenApiServer`), and `CrawlStatus`, `LinkInfo`, `ContentFormat`.

## [0.21.1] - 2026-10-06

### Fixed
- **Breaking** (released as a patch) — **cancelling a call now cancels it.** 23 method(s) that take a `CancellationToken` caught every exception to
  return a fallback (`null`, an empty result, a failure value) or to log and continue, and treated the caller's own
  cancellation the same way. They now let the caller's `OperationCanceledException` through; other failures behave
  as before. Affected: the crawlers (HTTP and Playwright), content extraction, chunking strategy selection and the web content processor.
  Migration: code that relied on a cancelled call returning `null`, an empty result or a failure value now
  receives `OperationCanceledException` — catch it where a cancellation is expected.

## [0.21.0] - 2026-10-05

### Removed
- **Breaking:** four interfaces that nothing implemented or called — `IContentRelationshipMapper`,
  `IPackageEcosystemAnalyzer`, `IProcessingOptimizationService`, `IRobotsTxtParser` — and the models only they used
  (the content-relationship, package-ecosystem, optimization and robots result types). They described features
  WebFlux does not have; robots.txt is honoured by the crawlers themselves (`CrawlOptions.RespectRobotsTxt`). Kept
  from those model files: `BreadcrumbItem`, `LinkType`, `RelationshipType`, `ChunkingStrategy`, `ContentAnalysis`,
  `SystemMetrics`, which the rest of WebFlux uses.

### Changed
- **Breaking:** `IChunkingStrategyFactory.CreateStrategyAsync` / `GetStrategyInfoAsync`, `ICrawler.IsUrlAllowedAsync`,
  `IPerformanceMonitor.GetStatisticsAsync` and `IResilienceService.SetCircuitBreakerStateAsync` take an optional
  `CancellationToken` and pass it on. An implementation of these interfaces adds the parameter; callers compile
  unchanged.

## [0.20.0] - 2026-10-05

### Changed
- **Breaking: `IContentExtractService.ExtractContentAsync` returns the `ExtractedContent` and throws
  `WebExtractionException` on failure** (`ErrorCode` — an `ExtractErrorCodes` constant such as `DisallowedByRobotsTxt`,
  `Timeout`, `NotFound`, `EmptyContent` — plus `Url` and `HttpStatusCode`). It returned a result object whose success
  flag every caller had to check besides catching exceptions.
  Migration: replace `if (!result.IsSuccess) … result.Error.Code … result.Data` with
  `try { var page = await ExtractContentAsync(url); } catch (WebExtractionException ex) { … ex.ErrorCode … }`.
- **Breaking: `ExtractBatchStreamAsync` yields `ExtractStreamItem`** — `Url` plus `Content` on success or `Failure`
  (`FailedExtraction`, the same type `ExtractBatchAsync` reports) on failure. A failed URL used to arrive without the URL
  it belonged to. Migration: `item.Content` for `result.Data`, `item.Failure` for `result.Error`.
- **Cancelling the caller's token now throws `OperationCanceledException`** from `ExtractContentAsync`,
  `ExtractBatchAsync` and `ExtractBatchStreamAsync`; it used to come back as a failed result with the `Timeout` code.
  A timeout inside the request is still `WebExtractionException` with `ExtractErrorCodes.Timeout`.

### Removed
- **Breaking: `ProcessingResult<T>`, `ProcessingResult` and `ProcessingError`** — nothing else returned them.

## [0.19.6] - 2026-10-05

### Changed
- **The packages now carry the LICENSE text**, so an application that redistributes them can ship the MIT notice
  from the package itself.

### Dependencies
- OpenAI 2.14.0.

## [0.19.5] - 2026-10-02

### Changed
- Re-pinned sibling package(s) `FluxCurator` 0.10.3 -> 0.10.4, `FluxCurator.Core` 0.10.3 -> 0.10.4. No source changes.

## [0.19.4] - 2026-10-01

### Changed
- Re-pinned sibling package(s) `Flux.Abstractions` 0.26.0 -> 0.27.0, `FluxCurator` 0.10.2 -> 0.10.3, `FluxCurator.Core` 0.10.2 -> 0.10.3. No source changes.

## [0.19.3] - 2026-09-30

### Changed
- Re-pinned sibling package(s) `FluxCurator` 0.10.1 -> 0.10.2, `FluxCurator.Core` 0.10.1 -> 0.10.2. No source changes.

## [0.19.2] - 2026-09-30

### Changed
- Re-pinned sibling package(s) `FluxCurator` 0.10.0 -> 0.10.1, `FluxCurator.Core` 0.10.0 -> 0.10.1. No source changes.

## [0.19.1] - 2026-09-30

### Changed
- Re-pinned sibling package(s) `FluxCurator` 0.9.1 -> 0.10.0, `FluxCurator.Core` 0.9.1 -> 0.10.0 — re-consumption of already-consumed iyulab packages. No source changes.

## [0.19.0] - 2026-09-29

### Fixed
- **`ChunkingOptions.SemanticThreshold` sets the semantic chunker's boundary.** It was passed to nothing, so the boundary was
  always FluxCurator's default. It now reaches `SemanticSimilarityThreshold`; its default is 0.5 (was an inert 0.7), so a
  caller who never set it sees no change.
- **`ExtractOptions.DomainMinIntervalMs` sets the per-domain interval of batch extraction.** The limiter used a fixed one
  second. The value replaces the limiter's default but never shortens a limit set for the domain (`SetDomainLimit`,
  robots.txt `Crawl-delay`). `IDomainRateLimiter` gains `ExecuteAsync<T>(domain, minimumInterval, operation, ct)`.
- **`GetAvailableChunkingStrategies()` lists the strategies the processor resolves** — the `ChunkingStrategyType` names —
  instead of a hand-kept copy.

### Removed
- **Breaking**: `ChunkingOptions.QualityThreshold`, `MaxParallelism` and `MinimizeMemoryUsage`. Nothing read them (only
  validation did); for memory-light chunking set `Strategy = ChunkingStrategyType.MemoryOptimized`. Delete the assignments.
- **Breaking**: `IChunkingStrategyFactory.RecommendStrategyAsync`. Nothing called it; `ChunkingStrategyType.Auto` chooses a
  strategy per document.

### Documentation
- `ExtractOptions.UseCache` says the cache works only with an `ICacheService` registered (`AddWebFlux()` registers none).

## [0.18.0] - 2026-09-29

### Fixed
- **`SubscribeAll` and `Subscribe<ProcessingEvent>` receive events.** Dispatch looked up only the event's exact runtime
  type, so a subscription to the base type — the documented way to see every event — received nothing. A subscription
  now receives every event derived from its type.
- **A subscriber that throws no longer fails the operation it observes.** An asynchronous handler's exception propagated
  out of `PublishAsync`; the crawler publishes inside its request `try`, so a subscriber bug turned into a failed page.
  It is now counted in `GetStatistics().PublishErrors`, like the synchronous handlers.

### Added
- **`ProcessWebsiteAsync` publishes the processing lifecycle** (`ProcessingStartedEvent` … `ProcessingCompletedEvent`),
  as `ProcessUrlAsync` and the configured pipeline did; it published nothing.
- **`ChunkGeneratedEvent` per chunk and `ProcessingFailedEvent` when a run throws** (the exception still reaches the
  caller), on every entry point. `ChunkGeneratedEvent.ChunkSize` is the chunk's length in characters.
- **`UrlProcessedEvent` / `UrlProcessingFailedEvent` end each crawler request** that `UrlProcessingStartedEvent` began:
  processed for a success status, failed (with `HTTP <status>` in `Error`) for an error status or a request that got no
  response.

### Removed
- **Breaking**: event types nothing published — `CrawlingStartedEvent`, `CrawlingCompletedEvent`, `PageCrawledEvent`
  (use `UrlProcessedEvent`), `ChunkingStartedEvent`, `ChunkingCompletedEvent` (use `ChunkGeneratedEvent`),
  `ImageProcessedEvent`, `ErrorOccurredEvent`, `PerformanceMetricsEvent` (use the `*Failed` events), and
  `CompositeEventSubscription`. A subscription to one of them never fired.
- **Breaking**: `IProgressReporter`/`IProgressTracker`, `ICrawlProgressReporter`/`ICrawlProgressTracker`,
  `CrawlProgressReporter` and their models (`ProgressInfo`, `JobProgress`, `JobStatus`, `ProgressLogEntry`, `ProgressLogLevel`,
  `ProgressStatistics`, `CrawlProgress`, `CrawlError`, `CrawlStatisticsDetails`, `CrawlErrorTypes`). The first had no
  implementation; the second was never registered or called, so no crawl ever reported through it. Progress is the event
  stream above: per-URL, per-chunk, every 10 chunks, and at the end.

## [0.17.0] - 2026-09-29

### Removed
- **Breaking**: `AddWebFluxMockAIServices`, `AddWebFluxOpenAIServices`, `AddWebFluxPerformanceMonitoring`,
  `AddWebFluxProgressReporting` and `AddWebFluxProcessingOptimization`. Their bodies were empty: calling them registered
  nothing. Remove the calls; nothing changes.

### Fixed
- **`ProcessWebsiteAsync` crawls with the `CrawlOptions.Strategy` you pass.** `DepthFirst` and `Sitemap` fell back to
  breadth-first on this path, so `CrawlStrategy.Sitemap` never read a sitemap there. `UseDynamicRendering = true` still
  routes to `Dynamic`.
- **The README's Quick Start compiles and runs.** It began with `using WebFlux;` (no such namespace) and read
  `chunk.ChunkIndex` (not a public member; use `SequenceNumber`). Every C# block in the README is now compiled by a test.
  The README no longer claims PDF extraction, progress tracking or events that are not published, says that
  `ProcessWebsiteAsync` without `CrawlOptions` processes the start page only, and shows how Semantic chunking gets its
  embedder (a FluxCurator `IEmbedder`) and how AI enhancement is turned on.

## [0.16.0] - 2026-09-24

### Added
- **`CrawlingConfiguration.MaxDepth` and `MaxPages`** (defaults 3 and 100). A configuration-driven site crawl
  (`ProcessAsync(WebFluxConfiguration)`) used a fixed depth 3 and 100 pages whatever the caller set; it now takes these.
  `ProcessUrlAsync` / `ProcessUrlsBatchAsync` still process only the page at each URL.

### Changed
- **`CrawlingConfiguration.Strategy` is a `CrawlStrategy`** (was `string`). A `"WebFlux"` configuration section still
  gives it by name (`"Sitemap"`); an unknown name is now a binding error instead of a silent fall back to
  `BreadthFirst`. **Breaking** for code that assigned a string: use `CrawlStrategy.Dynamic` and so on.
- **`ChunkingConfiguration.DefaultStrategy` is a `ChunkingStrategyType`** (was `string`), the type the per-call
  `ChunkingOptions.Strategy` already had. An unknown name is now a binding error; before, every document logged a
  warning and produced no chunks. **Breaking** for code that assigned a string: use `ChunkingStrategyType.Paragraph`
  and so on.

### Removed
- **Configuration that nothing read.** Setting any of these had no effect; code that sets them stops compiling
  (**Breaking**) — delete the lines.
  - `WebFluxConfiguration`: `Extraction`, `Logging`, `Caching`, `Security`, `Events`, `ProcessingOptimization`,
    `TokenCounting`, `DefaultTokenizerModel`, `CustomSettings`, `EnvironmentOverrides`, with their types
    (`LoggingConfiguration`, `CachingConfiguration`, `CacheTypeSettings`, `SecurityConfiguration`,
    `EventConfiguration`, `EventFilter`, `ProcessingOptimizationConfiguration`, `ResourceThresholds`,
    `CacheOptimizationSettings`, `TokenCountingConfiguration`, `TokenizerModel`).
  - `CrawlingConfiguration.DefaultAllowedContentTypes`.
  - `ChunkingConfiguration`: `DefaultQualityThreshold`, `DefaultSemanticThreshold`, `StrategyDefaults`,
    `NormalizeWhitespace`, `LanguageSettings` (and `LanguageChunkingSettings`).
  - `PerformanceConfiguration`: everything but `MaxDegreeOfParallelism`.
  - `AiEnhancementConfiguration.MaxRetries`.
  - `ExtractionConfiguration.IncludeLinkUrls`.
  - `CrawlConfiguration` (its depth/page limits moved to `CrawlingConfiguration`, see Added).
- The configuration examples in `docs/ARCHITECTURE.md`, `docs/TUTORIAL.md` and `examples/` now set only members that
  exist and are read.

## [0.15.0] - 2026-09-24

### Fixed
- **`ProcessUrlAsync` / `ProcessUrlsBatchAsync` produce chunks with a plain `AddWebFlux()` registration.** Two causes,
  both on the README's quick-start path:
  - They forced the dynamic (Playwright) crawler. Without the WebFlux.Playwright package `ProcessUrlAsync` threw
    `InvalidOperationException`, and `ProcessUrlsBatchAsync` caught that per URL and returned an empty list for every
    URL. They now use the static crawler; register WebFlux.Playwright and use the crawl APIs for JavaScript-rendered
    pages.
  - `AddWebFlux()` registered the chunking strategies but not FluxCurator's chunker factory they all resolve, so
    every document failed to chunk (a warning in the log, zero chunks). `AddWebFluxChunking()` now registers it
    (`AddFluxCurator()`, TryAdd-based: a host's own registration, such as one with an embedder, is kept).
- **`ProcessUrlsBatchAsync` no longer reports a pipeline that cannot run as an empty result per URL.** A setup error
  (`InvalidOperationException`, `NotSupportedException`) is thrown to the caller; a page that cannot be fetched or
  chunked still yields an empty list for that URL.
- **The chunking options passed to `ProcessUrlAsync` / `ProcessUrlsBatchAsync` are used as given.** The overlap was
  replaced by a fixed 50 and `MinChunkSize` was dropped.

- **The configuration you register is used.** `AddWebFlux(config => ...)` and a `"WebFlux"` configuration section
  bound `WebFluxConfiguration`, but nothing resolved it: every setting was ignored. `ProcessUrlAsync` /
  `ProcessUrlsBatchAsync` now start from it. The crawler takes `Crawling.DefaultTimeoutSeconds`, `DefaultDelayMs`,
  `MaxConcurrentRequests`, `DefaultRetryCount`, `RespectRobotsTxt`, `DefaultUserAgent`, `DefaultHeaders`,
  `DefaultExcludedExtensions` and `Strategy`. Chunking takes `Chunking.DefaultStrategy`, `MaxChunkSize`,
  `MinChunkSize` and `OverlapSize` when the call passes no options. AI enhancement follows `AiEnhancement`.
  Their defaults are now the values the processor used: 15 s timeout, no delay, 3 concurrent requests, the
  `CrawlOptions` exclusion list, 1000 / 100 / 50 for chunk size, minimum and overlap. With no configuration nothing
  changes.

### Changed
- **`ProcessUrlAsync` processes the page at that URL, not the site it links to.** It crawled up to 3 links deep and 100
  pages. Use `ProcessWebsiteAsync` for a site crawl.
- **`ProcessUrlAsync` no longer forces AI enhancement on.** It was switched on for testing; enhancement now follows
  the configuration (off by default). With no AI service registered nothing changes.

### Removed
- `ChunkingConfiguration.DefaultMaxChunkSize`, `DefaultChunkOverlap` and `DefaultMinChunkSize`. They duplicated
  `MaxChunkSize`, `OverlapSize` and `MinChunkSize`, and nothing read them. **Breaking** for code that set them: use
  the other three.

## [0.14.1] - 2026-09-23

### Fixed
- **A rewrite cut off at the output token limit no longer replaces the content.** `RewriteAsync` asks the completion
  service to report truncation (`TextCompletionOptions.ThrowOnTruncation`) and throws
  `Flux.Abstractions.TextCompletionTruncatedException` instead of returning the partial text; `EnhanceAsync` keeps the
  original, leaves `RewrittenContent` empty and still completes the summary and metadata passes. Applies with a
  completion service that can observe the completion reason; others return text as before.
- The docs snippets now call the API that exists (`ExtractBatchStreamAsync` / `ProcessWebsiteAsync`, `ChunkOverlap`,
  `ChunkingStrategyType`) — the README ships in the package.

### Changed
- Re-pinned sibling package(s) `Flux.Abstractions` 0.25.0 -> 0.26.0, `FluxCurator` 0.9.0 -> 0.9.1, `FluxCurator.Core` 0.9.0 -> 0.9.1 — re-consumption of already-consumed iyulab packages.

## [0.14.0] - 2026-09-22

### Added
- **`AiEnhancementConfiguration.Summary` and `.Rewrite`** — the summary and rewrite options the crawl path hands
  the enhancement service. Until now the path passed neither, so `SummaryOptions`/`RewriteOptions` could only
  reach a direct caller of `IAiEnhancementService`.

### Changed
- **`IChunkingStrategyFactory.CreateStrategyAsync` throws for a name it has no strategy for.** It used to log a
  warning and return the Paragraph strategy, so a caller that asked for a strategy with no implementation silently
  received a different one — `GetStrategyInfoAsync` on the same factory already refused unknown names. The
  `ArgumentException` message lists the available strategies (`GetAvailableStrategies()`).

### Removed
- **`ChunkingStrategyType.Intelligent`.** No strategy was registered for it: selecting it produced Paragraph chunks
  (see above). The remaining members keep their numbers (`MemoryOptimized` is still 6; 5 is left unused), so a
  numerically bound setting does not start meaning something else. Pick `Semantic` (needs an embedder) or `Smart`.
- **The multimodal subsystem.** `IImageToTextService` was a port the library had registration helpers for and never
  called — no crawl, extraction or chunking path asked it for anything; `IMultimodalProcessingPipeline` had no
  implementation and `AddWebFluxMultimodal` registered nothing. Removed with their models (`ImageToTextResult`,
  `MultimodalProcessingResult` and the rest of `MultimodalModels`), `ImageToTextOptions`, `MultimodalProcessingOptions`,
  and the members pointing at them: `ChunkingOptions.IncludeImageDescriptions`, `.EnableMultimodalProcessing`,
  `.MultimodalOptions` and the two `ChunkingConfiguration` twins. `AddWebFluxAIServices` loses its image type argument
  (`<TTextCompletion, TTextEmbedding>` and `<TTextCompletion>`). An image description never reached a chunk through
  these; `ExtractOptions.IncludeImages` (image URLs on the extracted content) is unchanged.
- **Three subsystems nothing registered or called — only their own tests constructed them.** An assignment or
  construction no longer compiles; there is no replacement in this library.
  - The site-configuration analyzer: `ISiteConfigurationAnalyzer`, `SiteConfigurationAnalyzer` and its model tree
    (`SiteConfiguration`, `SiteConfigurationInfo`, `Build`/`Content`/`Deployment`/`Plugin`/`Seo`/`SitePerformance`
    configuration, the nine `*Config` leaves such as `GitHubPagesConfig`, and the issue/recommendation/migration types).
  - Content reconstruction: `IContentReconstructor`, `IReconstructStrategy`, `IReconstructStrategyFactory`,
    `ReconstructStrategyFactory`, the five `*ReconstructStrategy` classes, `ReconstructOptions`,
    `ReconstructedContent`. For LLM summaries and rewrites of crawled content use `AiEnhancementConfiguration.Summary`
    / `.Rewrite` (added in this release).
  - `DomStructureChunkingStrategy` and `HtmlChunkingOptions`, with `ChunkingOptions.StrategySpecificOptions` — its only
    reader. The README and chunking guide listed `DomStructure` as a selectable strategy; no name ever selected it.
- **Three groups of public types no library method ever received (29 roster members).** `WebFluxOptions` and
  `WebFluxOptionsBuilder` (a duplicate of `WebFluxConfiguration`, which is what `AddWebFlux` binds — configure that
  instead); `AnalysisOptions` and `IContentAnalyzer` (the interface had no implementation and no registration);
  `PipelineOptions`, `PipelineStage` and `ExtractionOptions` (referenced by nothing). Constructing one no longer
  compiles; there is nothing to move the values to except `WebFluxOptions` → `WebFluxConfiguration`.
- **Fourteen public options that nothing read.** Each was declared with a default and acted on by no code in
  the library; an assignment no longer compiles. Where a value has somewhere to go, it is named:
  - `ChunkingOptions.ChunkSize` — an alias; use `MaxChunkSize`.
  - `ChunkingOptions.UseMemoryOptimization` — `MinimizeMemoryUsage` is the value the strategy factory reads.
  - `ChunkingOptions.EnableParallelProcessing` — per-document parallelism is
    `WebFluxConfiguration.Performance.MaxDegreeOfParallelism`.
  - `ChunkingOptions.UseStreaming` — streaming is the shape of the `IAsyncEnumerable` `ProcessAsync` overloads,
    not a switch.
  - `ChunkingOptions.CreateHierarchy`, `CustomSeparators`, `SplitCodeBlocks`, `SplitTables`, `IncludeMetadata` —
    no chunker here implements parent/child links, caller separators, splitting inside code or tables, or
    per-chunk metadata; nothing to move the value to.
  - `ExtractOptions.IncludeLinks` — extracted content has no links field (`IncludeImages` is the handled twin).
  - `MarkdownConversionOptions.EnableCodeHighlighting` (Markdig core ships no highlighter) and `CustomSettings`.
  - `ReconstructOptions.AdditionalOptions`, `TextCompletionOptions.AdditionalProperties` — extension bags with
    no reader.

### Fixed
- **Four options that were declared and read by nothing now do what they say.** `SummaryOptions.TargetLanguage`
  (the summary is written in that language) and `FocusOnKeyPoints` (key points only) become instructions in the
  summary prompt; `RewriteOptions.AddExamples` becomes one in the rewrite prompt; `ChunkingOptions.PreserveHeaders`
  reaches FluxCurator's `PreserveSectionHeaders`, so `false` now stops section headers from being prepended to
  chunks (hierarchical chunking). Defaults are unchanged.
- **`MarkdownConversionOptions` decides the conversion pipeline.** Its eleven remaining flags were declared while
  the Markdig pipeline was fixed in the constructor. `ConvertToHtmlWithStructureAsync` now builds the pipeline from
  the options — defaults reproduce the fixed pipeline byte for byte; a flag set to `false` removes that extension
  (`EnableTables`, `EnableTaskLists`, `EnableAutoLinks`, `EnableFootnotes`, `EnableMath`, `GenerateAnchorIds`),
  `EnableEmojis = true` adds one, `EnableExtensions = false` is plain CommonMark; `GenerateTableOfContents` /
  `ExtractImageInfo` gate those parts of the structure result; `ValidateLinks` fills each link's
  `ValidationResult` with a syntactic check (well-formed URI, no request).
- **`AnalyzeStructureAsync` returns the lists, quotes, math, footnotes and embeds it extracted.** The public result
  was reassembled without those five collections, so they were always empty to a caller.
- **`EnhancementOptions.TimeoutMs` bounds the enhancement.** It was declared (default 60 s) and the raw cancellation
  token was forwarded, so no enhancement was ever cut short; `EnhanceAsync` now cancels all its passes when the bound
  elapses (`<= 0` = no bound). A consumer whose LLM regularly takes longer than 60 s on a document now sees
  `OperationCanceledException` from enhancement — raise `TimeoutMs` (configuration: `AiEnhancement.TimeoutMs`).
- **The crawl path reads `AiEnhancementConfiguration.EnableRewrite`, `EnableParallelProcessing` and `TimeoutMs`.**
  It hard-coded `EnableRewrite = false` and parallel on, and dropped the timeout, so those three configuration
  members had no effect on crawled content. A consumer who set `EnableRewrite = true` in configuration starts
  getting rewritten content (an LLM call per document) — set it back to `false` if that was unintended.

## [0.13.0] - 2026-09-22

### Added
- **The metadata subsystem has a front door on the crawl path.** `AIWebMetadataExtractor` (five schema
  prompts, custom prompts, OpenGraph hints) and `HtmlMetadataExtractor` (meta tags, OpenGraph, Twitter Card,
  JSON-LD) were fully implemented, registered nowhere and called by nothing, and the five `CrawlOptions`
  members that describe them (`EnableMetadataExtraction`, `MetadataSchema`, `CustomMetadataPrompt`,
  `UseHtmlMetadata`, `MetadataExtractionMaxChars`) were read by no code. `ProcessWebsiteAsync` now runs
  `ICrawlMetadataEnricher` after extraction:
  - `UseHtmlMetadata` (default `true`, no AI needed): the HTML snapshot is attached to
    `ExtractedContent.Metadata.HtmlMetadata`; a title or description the extractor left empty is filled
    from OpenGraph. Fields the extractor already filled are never overwritten.
  - `EnableMetadataExtraction` (default `false`): the AI extractor runs with `MetadataSchema` /
    `CustomMetadataPrompt` and the snapshot as its hint, and its result is merged (what the AI did not answer
    is kept). It is built from the container's `IWebMetadataExtractor`, or from a registered
    `ITextCompletionService`; with neither, a warning is logged once and the result carries HTML metadata only.
    An AI result below `MinConfidence` is not merged.
  - `MetadataExtractionMaxChars` now does what its documentation always said: a long document reaches the
    AI as title + headings + the first N characters (`MetadataContentSampler`). Before, the whole body went.
  - `CrawlOptions.Validate()` refuses `MetadataSchema.Custom` without a `CustomMetadataPrompt`.
  - `AddWebFluxContentExtraction` registers `HtmlMetadataExtractor` and `ICrawlMetadataEnricher`
    (`CrawlMetadataEnricher`). **Breaking** for implementations of `IServiceFactory`: one new member,
    `TryCreateMetadataEnricher()`.
  Default behaviour for a consumer that sets nothing: the extractor's own fields are unchanged and
  `Metadata.HtmlMetadata` is additionally populated for HTML pages; no AI call is made.

## [0.12.0] - 2026-09-21

### Fixed
- **The crawler announces itself as one bot, with this project's contact URL.** Requests carried two
  product tokens (`WebFlux/1.0 … WebFlux-SDK/1.0 …`, one added by the DI registration and one by
  `HttpClientService`) and a contact URL that belongs to a different GitHub organisation. The default
  is now `WebFlux/{major}.{minor} (+https://github.com/iyulab/WebFlux)`, defined once in
  `WebFluxUserAgent.Default` and used by every option that defaults a User-Agent. A host that hands
  in an `HttpClient` with its own User-Agent keeps it.
- **`CrawlOptions.UserAgent` is sent.** It chose the robots.txt group and nothing else — the request
  went out under the default identity, so a crawl could be *allowed* as `MyBot` and *arrive* as
  someone else. The same value now goes on the page, robots.txt and sitemap requests.
- **robots.txt groups are matched on the product token (RFC 9309 §2.2.1).** The group was looked up
  by the whole User-Agent string, so `UserAgent = "MyBot/1.0"` never matched `User-agent: MyBot` and
  fell through to `*` — a site's rules for a named bot were ignored. `"MyBot/1.0 (+https://…)"` now
  follows the `MyBot` group, and the default identity follows a `User-agent: WebFlux` group.
  **This can turn a crawl that used to succeed into `DisallowedByRobotsTxt`** where a site
  disallows your bot by name; that is the site's instruction finally being read.
- **`CrawlOptions.CustomHeaders` is sent**, per request (not through the shared `HttpClient`'s default
  headers, so concurrent crawls cannot see each other's values), on the HTTP and Playwright crawlers.
  The 0.10.0 note that it "is not sent" is resolved by this.

- **Retries belong to one layer, and only what can change is asked again.** `ExtractContentAsync`
  wrapped the crawler's retry loop in its own, so a transport error cost
  `(ExtractOptions.MaxRetries + 1) x (CrawlOptions.MaxRetries + 1)` requests — 12 with the defaults,
  8 measured with `MaxRetries = 1` — and it retried *every* unsuccessful result, so a 404 was asked
  three times with backoff in between. The extract path now owns its retries (the crawler is called
  with `MaxRetries = 0`), and both layers share one rule: transport errors, 408, 429 and 5xx are
  retried; 404, 403, 410 and the like are an answer. Direct crawls (`CrawlAsync`) gain the 408/5xx
  retry they did not have; a robots.txt refusal and a timeout stay final.
- **`CrawlResult.TimedOut` is set on the site crawl, not only on `CrawlAsync`.** `CrawlWebsiteAsync`
  (breadth-first and depth-first) and `CrawlWebsiteParallelAsync` re-emitted each page's result by
  listing its members, and the list predated `TimedOut` — so in 0.11.0 a page that timed out inside a
  site crawl came back with `TimedOut = false` and only the message said why. The depth-first crawl
  lost `DisallowedByRobotsTxt` the same way, and reported a disallowed URL as a plain failure where
  the breadth-first crawl skips it; it now skips it too. The result is derived
  (`result with { Depth = depth }`), so a member added later cannot be dropped there again.
- **A non-positive `CrawlOptions.TimeoutMs` is rejected once, by name.** Since 0.11.0 reads the
  option, `TimeoutMs = 0` failed *every page* with "Timeout must be positive … (Parameter 'timeout')".
  `CrawlOptions.Validate()` already called the value invalid, but only `ProcessWebsiteAsync` asked it;
  every crawler entry point now does, before any request: `ArgumentException` —
  "Invalid crawl options: TimeoutMs must be greater than 0". `0` does not mean "no timeout".
  **Behaviour change: this applies to everything `Validate()` rejects** (`MaxPages <= 0`, `MaxDepth < 0`,
  `ConcurrentRequests <= 0`, `MaxRetries < 0`, a negative delay, `MinConfidence` outside 0..1) — values
  a direct crawler call used to accept. `ExtractOptions.TimeoutSeconds = 0` was already rejected this way.

### Added
- `WebFluxUserAgent` (`Default`, `ProductToken`, `ContactUrl`) and `RobotsTxt.ProductToken(string)`.

### Changed
- **Breaking (binary; source-compatible unless you derived from it): `CrawlResult` is a `record`**
  (it was a class with `init` members). Object initialisers and member reads compile unchanged —
  rebuild against 0.12.0. Equality is now by value, `ToString()` prints the members, and `with`
  works on it. A class that derived from `CrawlResult` becomes a record too.
- **Breaking (subclasses only):** `BaseCrawler.ExtractUrlsFromSitemapAsync` takes the `CrawlOptions`
  instead of a timeout, and `FetchRobotsTxtAsync` takes the request headers — both so the identity
  and headers reach every request.
- Default values of `ExtractOptions.UserAgent`, `PipelineOptions.UserAgent`,
  `WebFluxOptions.DefaultUserAgent` and `CrawlingConfiguration.DefaultUserAgent` are
  `WebFluxUserAgent.Default`.

## [0.11.0] - 2026-09-21

### Fixed
- **`CrawlOptions.TimeoutMs` and `ExtractOptions.TimeoutSeconds` now bound the request on the HTTP
  crawlers.** Neither was read there: the only timeout in force was a fixed 30 s on the shared
  `HttpClient`, so a 2-second timeout let an 8-second page through, and any value above 30 s was
  silently capped. The timeout is now applied per request and covers every request a call makes —
  the page, its robots.txt (which precedes every page fetch) and a sitemap. Correction to the 0.10.0
  notes below: they called `Timeout` "a second spelling of a knob already wired on this same class";
  it was wired in the Playwright package only.
- **A timeout is no longer retried.** It used to be retried like any other failure — `MaxRetries + 1`
  attempts in the crawler (four by default), multiplied again by `ExtractOptions.MaxRetries + 1` on
  the single-URL path — so one slow page could hold a call for minutes whatever the caller asked
  for. The decision, on purpose: a caller who asked for 2 s hears back in about 2 s; one who can
  wait longer says so with a larger timeout. Transport errors and HTTP 429 are retried as before.
- **`IHttpClientService.SetTimeout` works after the first request.** It assigned
  `HttpClient.Timeout`, which throws once a request has been sent. It now sets the default used by
  requests that do not pass their own timeout (a default, not a ceiling).

### Added
- `CrawlResult.TimedOut` — distinguishes a timeout from a failed request, the way
  `DisallowedByRobotsTxt` distinguishes a policy refusal. On the extract API it maps to
  `ExtractErrorCodes.Timeout` (it used to arrive as the catch-all network/unknown code).
- `timeout` parameter on `IHttpClientService.GetAsync` / `GetStringAsync` / `GetBytesAsync` /
  `HeadAsync`: a per-request timeout covering the whole response. Expiry throws `TimeoutException`;
  caller cancellation stays `OperationCanceledException`.

### Changed
- **Breaking: the four `IHttpClientService` request methods take `TimeSpan? timeout` before the
  cancellation token.** Callers that pass the token by name are unaffected; positional callers and
  implementers add the parameter.
- **Breaking: `BaseCrawler.ExtractUrlsFromSitemapAsync` takes the request timeout** (protected; only
  subclasses that override it are affected).
- The internal crawl paths that already set `TimeoutMs = 15000` now get 15 s rather than the fixed
  30 s — the value they asked for.

### Removed
- **Breaking: `CrawlOptions.TimeoutSeconds`.** A second spelling of `TimeoutMs` that nothing read
  except its own validation. Migration: `TimeoutMs = seconds * 1000`. Validation now checks
  `TimeoutMs > 0`. (`ExtractOptions.TimeoutSeconds` is that class's only spelling and stays.)

## [0.10.0] - 2026-09-21

### Fixed
- **`CrawlOptions.FollowExternalLinks` and `.AllowedDomains` now decide the crawl's host scope.**
  The scope was hardcoded to "same host as the start URL" and both options were read by nothing, so
  `FollowExternalLinks = true` was silently ignored — the permissive direction, where a consumer
  asks for a wider crawl and quietly gets a narrow one. `AllowedDomains` additionally documented the
  opposite of what happened ("empty allows every domain"; empty meant same-host only). Now:
  `FollowExternalLinks = true` removes the host restriction, and `AllowedDomains` entries widen it
  to those hosts and their subdomains (`example.com` covers `docs.example.com`). **Defaults are
  unchanged** — `false` and an empty set both mean same-host, which is what the crawler already did.
  Widening the host scope does not bypass the other filters (`ExcludedExtensions`,
  `IncludeUrlPatterns`, `ExcludeUrlPatterns`, robots.txt).

### Removed
- **Breaking: twelve `CrawlOptions` properties that nothing read.** Each was declared and
  documented, several carried non-default values, and setting any of them changed nothing and
  reported nothing. Migration for every item: delete the assignment; it never had an effect.
  - **Described a feature this library does not have** — `StartUrls` (every entry point takes the
    URL as a parameter, so no code path could consult it), `PriorityUrls` (the frontier is a plain
    FIFO queue), `DownloadImages` and `MaxImageSizeBytes` (nothing fetches image bytes; the
    multimodal port takes an image *URL* and the consumer's model fetches it), `AllowedContentTypes`
    (there is no content-type gate — `ExcludedExtensions` and the URL pattern lists are the filter).
  - **Configured a cache that exists only on the other API** — `UseCache` (defaulted to `true`) and
    `CacheExpirationMinutes`. Caching lives on the `ExtractContentAsync` path and reads
    `ExtractOptions`; the crawl path has no cache at any point. Use `ExtractOptions.UseCache` /
    `.CacheExpirationMinutes`, which are read.
  - **A second spelling of a knob already wired on this same class** — `Timeout` (use `TimeoutMs`),
    `MaxConcurrency` (use `ConcurrentRequests`), `DelayBetweenRequests` (use `DelayMs`, itself an
    alias of `DelayBetweenRequestsMs`), and `Headers` (a same-type duplicate of `CustomHeaders`).
    Two of these were documented "llms.txt 최적화용"; there is no llms.txt handling in this library.

### Changed
- **`CrawlOptions.CustomHeaders` now says that it is not sent.** Nothing puts request headers on the
  wire: the static crawlers call `HttpClient.GetAsync(url)` without them, and the Playwright path
  sets only User-Agent. Wiring it needs a decision between a per-request `HttpRequestMessage` and
  mutating the shared `HttpClient`'s defaults (which leaks between concurrent crawls), so until that
  is made the XML doc states the limitation rather than leaving the promise standing.
- Re-pinned sibling package(s) `FluxCurator` 0.8.3 -> 0.9.0, `FluxCurator.Core` 0.8.3 -> 0.9.0 — re-consumption of already-consumed iyulab packages. No source changes.

## [0.9.0] - 2026-09-20

### Fixed
- **robots.txt rules are applied per [RFC 9309](https://www.rfc-editor.org/rfc/rfc9309.html).** The
  matcher behind the gate connected in 0.8.0 had never run before that release, and it got three
  things wrong on first contact with real files:
  - **An empty value is not a rule.** `Disallow:` with no value was stored as a pattern, and every
    path starts with the empty string, so `User-agent: *` + `Disallow:` — the canonical "everything
    is allowed" file — refused every page of the site. An empty `Allow:` had the mirror problem.
    **This is the one that reaches ordinary sites**, and it is why 0.8.0 should be skipped.
  - **A group spans consecutive `User-agent` lines**, and groups repeated for the same product
    token are combined rather than replaced (section 2.2.1). The parser stored the rules collected
    so far under the *previous* agent, so a file opening with two agent lines left the first agent
    with no rules at all.
  - **The most specific match wins**, measured in octets, with an allow winning a tie
    (section 2.2.2). Any matching `Allow` prefix used to return before `Disallow` was looked at,
    whatever the lengths.
  `*` and `$` are interpreted now (section 2.2.3), and product tokens match case-insensitively.
  Percent-encoding normalisation of the compared operands (the table in section 2.2.2) is **not**
  implemented: a pattern written `/foo/%62%61%7A` does not match the path `/foo/baz`.
- **A robots.txt refusal is not retried.** On the single-URL extract path it went round the
  `MaxRetries` backoff loop, so a decision that takes 29 ms on `CrawlAsync` took three seconds on
  `ExtractContentAsync`.
- **A robots.txt refusal carries its own error code.** `CrawlResult.DisallowedByRobotsTxt` did not
  survive into `ProcessingResult`: a refusal arrived as `Error.Code = "Unknown"` (derived from
  status code 0), indistinguishable from a network failure. It is now
  `ExtractErrorCodes.DisallowedByRobotsTxt`.

### Added
- **`ExtractOptions.RespectRobotsTxt`** (default `true`). 0.8.0's note told callers to pass
  `RespectRobotsTxt = false`, but `ExtractOptions` had no such field, so the opt-out it described
  was unreachable from the extract API. The default does not change the posture.
- **`RobotsTxtInfo.Access`** (`RobotsTxtAccess`: `Unavailable` / `Parsed` / `Unreachable`) — a file
  that said nothing and a file that could not be read used to be the same value.
- **`WebFlux.Core.Utilities.RobotsTxt`** — parsing and matching as one directly testable unit.

### Changed
- **A robots.txt that answers 5xx is now a complete disallow** (section 2.3.1.4); a 4xx allows
  everything (section 2.3.1.3). Previously every non-2xx meant "no rules", so a server erroring on
  `/robots.txt` was read as permission. A transport failure (DNS, TLS, timeout) is still treated as
  *unavailable* rather than unreachable: section 2.3.1.4 lets a crawler that has been unable to
  reach the file fall back to that, and this library holds no state across calls, so it cannot tell
  a first failure from a persistent one.

## [0.8.0] - 2026-09-20

### Fixed
- **`CrawlOptions.RespectRobotsTxt` now reaches the crawler.** The option shipped with a default of
  `true`, the README promised robots.txt handling in its feature list and set the option in its usage
  example, and nothing in the crawl path read it: `IsUrlAllowedAsync` existed but was only reachable
  by a caller who knew to call it, because the crawl loop's admission check (`ShouldCrawlUrl`) is
  synchronous and fetching robots.txt is not. `CrawlWebsiteAsync` now applies the check before each
  URL is fetched, on both its sequential and its parallel path.
  **Behaviour change:** because the option defaults to `true`, a crawl that previously reached a
  disallowed path will now skip it. Set `RespectRobotsTxt = false` for the previous behaviour.
  robots.txt is fetched once per host per crawl, not once per URL; the public `IsUrlAllowedAsync`
  keeps its per-call fetch. Both share one implementation of what the rules mean.
- **The single-URL `CrawlAsync` honours robots.txt too**, on the HTTP crawlers and on
  `PlaywrightCrawler`. A caller that fetches pages one at a time never goes through the crawl loop,
  so a gate that lived only there never saw those requests. A disallowed URL is not fetched; the
  result has `IsSuccess = false` and the new `CrawlResult.DisallowedByRobotsTxt = true`, which tells
  a policy skip from a failed request. **Behaviour change:** passing no options means the defaults,
  so `CrawlAsync(url)` respects robots.txt as well; pass `RespectRobotsTxt = false` to opt out.
- **robots.txt is read from the URL's own port.** The lookup dropped the port, so a site on
  `:8080` was judged by the rules of whatever answers on the default port of that host.

### Added
- `CrawlResult.DisallowedByRobotsTxt`.

### Removed
- **Breaking: `CrawlStrategy.Intelligent` and `IntelligentCrawler`.** The crawler never made a
  request: it returned `IsSuccess = true` with the placeholder text
  `"Basic Intelligent crawl result for {url}"` as the page content, so a consumer that chose the
  strategy indexed that sentence instead of the page. Use `BreadthFirst` (or `Dynamic` for rendered
  pages). `CrawlerKeys.Intelligent` is removed with it; code that resolves the keyed crawler
  `"Intelligent"` now gets `null` and should fall back to `CrawlerKeys.BreadthFirst`.
- **Breaking: `CrawlStrategy.Priority`.** No crawler implemented it; requesting it threw
  `ArgumentException`.
- The remaining `CrawlStrategy` members keep their numeric values (`BreadthFirst = 0`,
  `DepthFirst = 1`, `Sitemap = 2`, `Dynamic = 5`); 3 and 4 stay unassigned.
- **Breaking: `IAiTxtParser`, `ILlmsParser`, `IManifestParser`, `ISitemapAnalyzer` and their model
  types** (`AiTxt*`, `Llms*`, `WebManifest*`, sitemap-analysis models). Nothing implemented or used
  them, and the README listed ai.txt, llms.txt and manifest.json as supported on their strength.
  `ChangeFrequency` stays. The README now lists only what the library does.

## [0.7.4] - 2026-09-19

### Fixed
- Exception messages thrown by `ChunkingStrategyFactory` (missing strategy name, unknown strategy, strategy creation failure) were not in English, unlike the library's log messages. They are now English with unchanged meaning.

## [0.7.3] - 2026-09-17

### Changed
- Re-pinned sibling package(s) `FluxCurator` 0.8.2 -> 0.8.3, `FluxCurator.Core` 0.8.2 -> 0.8.3 — re-consumption of already-consumed iyulab packages. No source changes.

## [0.7.2] - 2026-09-15

### Changed
- Re-pinned sibling package(s) `Flux.Abstractions` 0.24.0 -> 0.25.0, `FluxCurator` 0.8.1 -> 0.8.2, `FluxCurator.Core` 0.8.1 -> 0.8.2 — re-consumption of already-consumed iyulab packages. No source changes.
- Raised `Microsoft.Extensions.*` package references to 10.0.12 (latest servicing release). `FluxCurator` 0.8.2 declares `Microsoft.Extensions.DependencyInjection.Abstractions >= 10.0.11`, so the previous 10.0.8 references failed restore with a package-downgrade error.

## [0.7.1] - 2026-09-11

### Changed
- SourceLink 을 취약 권고(CVE-2026-62900, `Microsoft.Build.Tasks.Git`)가 걸린 라인에서 패치된
  라인으로 옮겼다. 빌드 시점 도구라 패키지 의존성·공개 API 는 바뀌지 않는다.
  옮기기 전에는 경고가 error 로 승격돼 **빌드 자체가 실패**했다.

## [0.7.0] - 2026-08-07

### Changed (Breaking) — 동적 렌더링이 별도 패키지 `WebFlux.Playwright` 로 분리됐다

**동적 렌더링을 쓰는 소비자는 `WebFlux.Playwright` 를 추가해야 한다.** 쓰지 않는 소비자는
아무것도 하지 않아도 되며, 그쪽이 이 변경의 목적이다.

`Microsoft.Playwright` 는 WebFlux 의 무조건 의존이었다. 브라우저 자동화를 전혀 쓰지 않는
소비자도 그것을 통해 플랫폼별 Node 런타임을 배포 산출물에 실었다 — self-contained 단일 RID
publish 에서 **460 MB 규모의, 대상 플랫폼도 아닌 런타임 4종**이 실린 사례가 실측됐다. 정적
크롤링만 쓰는 소비자에게 이것은 전부 낭비이며, 그들이 선택한 적 없는 비용이다.

- `Microsoft.Playwright` 가 `WebFlux` 의 의존성 목록에서 빠졌다.
- `PlaywrightCrawler` 와 `AddWebFluxPlaywright()` 가 `WebFlux.Playwright` 로 이동했다.
  **네임스페이스와 메서드 이름은 그대로**이므로 `using` 과 호출부는 바뀌지 않는다 —
  패키지 참조만 추가하면 된다.
- `CrawlStrategy.Dynamic` 은 계약값이므로 **enum 에 그대로 남는다.** 구현이 없을 뿐이다.

**등록 없이 동적 렌더링을 요청하면** — `CrawlStrategy.Dynamic` 이든 `UseDynamicRendering = true`
든 — 어느 패키지가 빠졌는지와 대안을 함께 알려주는 `InvalidOperationException` 으로 실패한다.
세 경로(크롤러 팩토리 둘, 옵션 하나)가 서로 다르게 실패하던 것을 하나로 통일했다. 이전에는
경로에 따라 널 참조가 되거나 서비스 키를 언급하는 DI 예외가 났고, 어느 쪽도 렌더링이나 패키지를
언급하지 않았다.

### Removed — `SmartCrawler`

정적/동적 자동 감지 크롤러였으나 **어디에도 배선돼 있지 않았다** — DI 등록도, 팩토리 분기도,
대응하는 `CrawlStrategy` 값도 없었고 문서·예제·테스트의 참조도 0건이었다. 손으로 직접 생성하지
않는 한 도달할 수 없는 public 타입이었다. 공개 표면 제거이므로 기록해 둔다.

### Added — `CrawlerKeys`

크롤러 등록 키를 상수로 노출한다. 구현을 제공하지 않는 크롤러를 외부 패키지가 채우는 구조가
되면서 키가 패키지 간 계약이 됐고, 계약을 문자열 리터럴로 양쪽에 흩어 두지 않기 위한 것이다.

## [0.6.0] - 2026-08-06

### Changed (Breaking) — 청킹을 FluxCurator 에 위임

**청크 경계가 바뀐다. 이전 버전으로 만든 인덱스는 재구축해야 한다.**

WebFlux 는 문단·고정크기·시맨틱 청커를 자체 구현으로 갖고 있었다. FluxCurator 가 이미 소유한
청커의 축소 재구현이었고, 축소된 부분이 곧 결함이었다 — 어느 것도 실패로 드러나지 않는다.
청크는 반환되기 때문이다. 요청한 청크가 아닐 뿐이다.

- **`MaxChunkSize` 가 문서대로 토큰 수로 동작한다.** 이전에는 `string.Length` 와 비교했다.
  512 를 선언한 호출자는 512 **문자**를 받았고, 오차가 문자당 토큰 비율이라 **크기가 언어마다
  달랐다** — 같은 선언에서 영어 문서 하나가 5청크로 나왔고 토큰 기준으로는 1청크였다.
  호출자가 보정할 수도 없었다. 보정 계수가 텍스트에 따라 달라지기 때문이다.
- **`ChunkOverlap` 이 동작한다.** 9개 전략 중 어느 것도 이 값을 읽지 않았다. 50 을 설정한
  호출자는 겹침 0 을 받았고, 설정이 무효라는 신호는 어디에도 없었다.
- **`Semantic` 이 임베더를 요구한다.** 이전에는 임베더가 없으면 문단 분할로 폴백하면서 결과를
  계속 "Semantic" 으로 라벨했다 — 그럴듯한 답이지만 요청은 이행되지 않았다. 이제 무엇이
  없는지 밝히며 예외를 던진다.
- **`Language` 기본값이 전달되지 않는다.** `ChunkingOptions.Language` 는 `"ko"` 로 기본
  설정되는데 이는 아무도 선택하지 않은 값이다. 토큰 크기는 언어별로 추정되므로, 그 기본값을
  그대로 넘기면 영어 문서를 한국어 비율로 재고 그것을 호출자의 선택이라 부르게 된다.
  값이 비어 있으면 언어를 감지에 맡긴다.
- **`Smart` 가 모든 헤딩에서 섹션을 연다.** 이전에는 누적 텍스트가 이미 크기를 넘은 뒤에만
  섹션을 열었다 — "여기 이음매가 있다" 와 "충분히 쌓였다" 를 뒤섞은 것이라, 그 크기 아래의
  문서에서는 헤딩이 통째로 무시되고 구조 인식을 표방한 이름 아래 문단 분할로 퇴화했다.
- **`MemoryOptimized` 는 위임 별칭이 됐다.** 스트리밍을 표방했으나 스트리밍하지 않았다 —
  텍스트 전체를 문자열로 받아 잘랐다. 고정 크기 청킹과 구별되는 유일한 동작이 그 조각을
  문자로 잰다는 것이었고, 그것이 결함이다. 100 청크마다 `GC.Collect` 를 호출하던 것도 함께
  사라졌다. 호스트 프로세스가 내려야 할 결정이었다.

**마이그레이션**

- 전략 **이름은 그대로다**(`FixedSize` / `Paragraph` / `Semantic` / `Smart` /
  `MemoryOptimized` / `Auto` / `DomStructure`). 이름으로 전략을 고르는 코드는 수정이 필요 없다.
- 타입으로 직접 생성하던 코드는 바뀐다: `FixedSizeChunkingStrategy` ·
  `ParagraphChunkingStrategy` · `SemanticChunkingStrategy` · `MemoryOptimizedChunkingStrategy`
  는 타입으로서 제거됐다. `FluxCuratorChunkingStrategy.FixedSize(...)` 등 정적 팩토리를 쓰거나
  종전대로 이름으로 해석한다.
- `SmartChunkingStrategy` 와 `AutoChunkingStrategy` 는 `FluxCurator.Core.Core.IChunkerFactory`
  를 필요로 한다. `AddWebFluxChunking()` 을 쓰면 자동으로 등록된다.
- `DomStructure` 는 그대로다. HTML 구조 분할은 텍스트 청킹이 아니며 위임 대상이 없다.

### Changed — 의존성

- `FluxCurator` / `FluxCurator.Core` **0.8.1** 참조 추가. 릴리스 순서상 WebFlux 는
  FluxCurator 다음이다.

## [0.5.4] - 2026-08-02

### Changed
- `Flux.Abstractions` 핀을 `0.24.0`으로 갱신. 계약 패키지가 독립 리포·독립 버전 라인으로 분리됐다.
  이전에는 이 패키지를 소비하는 패키지 안에서 생산돼 의존 그래프에 순환이 있었고, 그 때문에 이 핀이
  여러 릴리스 뒤에 묶여 있었다. API 변경 없음 — 기존 핀(`0.13.12`)과 타입이 동일하다.

## [0.5.0] - 2026-04-14

### Changed (Breaking)

#### 이벤트 시스템 정리
- 모든 `*EventV2` 클래스 제거 (v0.x 단계에서 V2 명명은 부적절)
- 정식 이벤트 클래스를 `Core/Models/Events/` 네임스페이스로 통합
  - `CrawlingEvents.cs`: `CrawlingStartedEvent`, `CrawlingCompletedEvent`, `PageCrawledEvent`, `UrlProcessingStartedEvent`, `UrlProcessedEvent`, `UrlProcessingFailedEvent`
  - `ChunkingEvents.cs`: `ChunkingStartedEvent`, `ChunkingCompletedEvent`, `ChunkGeneratedEvent`
  - `ExtractionEvents.cs`: `ContentExtractionStartedEvent`, `ContentExtractionCompletedEvent`, `ContentExtractionFailedEvent`, `ImageProcessedEvent`
  - `ProcessorEvents.cs`: `ProcessingStartedEvent`, `ProcessingProgressEvent`, `ProcessingCompletedEvent`, `ProcessingFailedEvent`
  - `MonitoringEvents.cs`: `ErrorOccurredEvent`, `PerformanceMetricsEvent`
- Services 계층(`EventPublisher.cs`, `WebContentProcessor.cs`, `BaseContentExtractor.cs`)에 흩어져 있던 이벤트 정의를 모두 Core 계층으로 이동
- `ProcessingEvent.cs`는 base class와 `EventSeverity`만 보존
- 이벤트 속성을 `set` → `init`으로 전환, invariant 필드는 `required` 강제
- `#if NET8_0_OR_GREATER` 가드 제거 (.NET 10 단일 타깃)
- 사용처 호환성: 소비자는 `using WebFlux.Core.Models.Events;` 추가 필요

### Documentation
- README의 `IEventPublisher` 사용 가이드를 정확한 이벤트명/카테고리 표로 보강
- CLAUDE.md 주요 인터페이스에 `IEventPublisher` 항목 추가

## [0.3.0] - 2026-02-07

### Added

#### 옵션 검증 프레임워크
- `IValidatable` 인터페이스 및 `ValidationResult` 모델 추가
- 10개 옵션 클래스에 `Validate()` 메서드 구현 (`ChunkingOptions`, `CrawlOptions`, `ExtractOptions`, `AnalysisOptions`, `ReconstructOptions`, `PipelineOptions`, `MultimodalProcessingOptions`, `TextCompletionOptions`, `ImageToTextOptions`, `HtmlChunkingOptions`)
- 진입점 메서드(`ProcessUrlAsync`, `ProcessWebsiteAsync`, `ExtractContentAsync`, `ExtractBatchAsync`)에서 자동 검증

#### URL 정규화 및 패턴 필터링
- `UrlNormalizer` 유틸리티 추가 (scheme/host 소문자화, www 제거, 기본 포트 제거, 후행 슬래시 정리, fragment 제거)
- `BaseCrawler`의 URL 중복 체크가 정규화된 URL 기반으로 개선
- `IncludeUrlPatterns` / `ExcludeUrlPatterns` 패턴 필터링 구현

#### 인터페이스 분리 (ISP)
- `IContentExtractService` 인터페이스 추가 (추출 전용 소비자용)
- `IContentChunkService` 인터페이스 추가 (청킹 전용 소비자용)
- `IWebContentProcessor`가 두 인터페이스를 상속하는 파사드로 변환
- DI 등록 시 집중 인터페이스 자동 등록

#### 이벤트 시스템 통합
- `Core/Models/Events/` 디렉토리에 이벤트 통합 (`CrawlingEvents`, `ExtractionEvents`, `ChunkingEvents`, `ProcessorEvents`, `MonitoringEvents`)

### Changed
- `ContentExtractorFactory`가 콘텐츠 타입 기반 키드 서비스 선택 지원
- `WebContentProcessor`에 선택적 `IResilienceService` 연동 (재시도 2회, Exponential Backoff)
- `ProcessUrlsBatchAsync` 병렬 처리 구현 (기존 stub 대체)
- `ProcessHtmlAsync` 실제 구현 (기존 stub 대체)

### Deprecated
- `CrawlOptions.IncludePatterns` / `ExcludePatterns` → `IncludeUrlPatterns` / `ExcludeUrlPatterns` 사용 권장
- `EventPublisher.cs` 내 레거시 이벤트 클래스들 (`CrawlStartedEvent`, `CrawlCompletedEvent`, `CrawlErrorEvent`, `CrawlWarningEvent`)

---

## [0.1.9] - 2026-01-19

### Changed
- Updated Microsoft.SourceLink.GitHub to 10.0.102 (from 8.0.0)

### Maintenance
- Cleaned up internal development documentation files
- Updated tutorial documentation for .NET 10 requirements

---

## [0.1.8] - 2025-12-XX

### Changed
- Centralized build properties with Directory.Build.props
- Centralized package version management with Directory.Packages.props
- Updated all NuGet packages to latest versions

### Maintenance
- Improved project structure with central package management

---

## [0.1.7] - 2025-11-23

### Added

#### Integration Interfaces (P0)
- `IEnrichedChunk` interface for FluxIndex compatibility
- `ISourceMetadata` interface for source document metadata
- `SourceMetadata` model with factory methods for conversion
- `WebContentChunk` now implements `IEnrichedChunk` for seamless integration

#### Web Document Metadata (P0/P1)
- `WebDocumentMetadata` model with comprehensive web standards support:
  - SEO metadata (title, description, keywords, robots, canonical)
  - Open Graph protocol (og:title, og:description, og:image, og:type, og:site_name)
  - Twitter Card data
  - Schema.org JSON-LD structured data
  - Language detection (HTML lang, HTTP headers, content analysis)
  - Site context (breadcrumbs, related pages, navigation)
- `IWebDocumentMetadataExtractor` interface
- `WebDocumentMetadataExtractor` service with full implementation

#### DOM Structure-based Chunking (P1)
- `DomStructureChunkingStrategy` preserving HTML semantic boundaries
- `HtmlChunkingOptions` for fine-grained chunking control
- Support for heading hierarchy preservation
- Special handling for code blocks, tables, and lists
- Small chunk merging for optimal chunk sizes

#### Batch Crawling Progress (P1)
- `CrawlProgress` model with detailed statistics
- `ICrawlProgressReporter` interface
- `CrawlProgressReporter` with async streaming support
- `CrawlProgressTracker` for real-time progress tracking
- Detailed error tracking and statistics

### Changed
- `WebContentChunk`: Added `HeadingPath`, `SectionTitle`, `ContextDependency`, `Source` properties
- `WebContent`: Added `OriginalHtml` property for DOM-based chunking
- Updated to AngleSharp 1.2.0 for HTML DOM parsing

### Dependencies
- Added: AngleSharp 1.2.0

---

## [0.1.6] - 2025-11-XX

### Changed
- Updated target framework to .NET 10.0
- Updated all dependencies to latest versions

---

## [0.1.5] - Previous Release

Initial public release with core functionality.
