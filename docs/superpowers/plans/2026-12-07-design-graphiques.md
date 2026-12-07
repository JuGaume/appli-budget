# Design plus propre et graphiques — plan de construction

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A common visual theme, a grouped menu, a home page following mockup A (balance cards, settlement banner, "Où part l'argent" donut, month summary, htmx month navigation) and a 12-month balance curve on the forecast page.

**Architecture:** Chart geometry is computed by small pure classes in `src/BudgetFoyer.Web/Charts/` (unit-tested), and Razor partials only emit the SVG. The theme is one CSS layer on top of Bootstrap 5 (CSS variables + a few classes) plus a locally served Inter font. No calculation or data changes.

**Tech Stack:** .NET 10, Razor Pages, Bootstrap 5 (local), htmx 2 (local, already in the layout), xUnit + WebApplicationFactory.

**Spec:** `docs/superpowers/specs/2026-12-07-design-graphiques-design.md` (its "Précisions" section is binding).

## Global Constraints

- No new NuGet or JS library. Everything served from `wwwroot` (no Google Fonts, no CDN).
- Colours, copied from the spec: background `#F6F7F9`, card white with border `#E4E7EC` and 16 px radius, text `#1C1E24`, secondary `#5B6170`, accent `#2F5BEA`, up `#0F7A4F`, down `#B42318`. Category palette in order: `#2F5BEA`, `#14A39A`, `#E8873A`, `#7B5CD6`, `#6B7A99`, `#D65C8F`, `#C9A227` (index = position of the category in the list of ALL categories sorted by Id, modulo 7). Account colours: Common `#2F5BEA`, A `#E8873A`, B `#14A39A`.
- French UI text; amounts with `Fr.Money`; month names in French (`Fr.Culture`).
- Charts read the same numbers as the page (`BudgetCalculator`, `AccountCalculator`, `ForecastCalculator`); no new money rule.
- SVG charts: `role="img"` + `aria-label`; tooltips via SVG `<title>`.
- Existing tests stay green; assertions on moved text may be retargeted but must still check the same figures/sentences.
- This branch starts from `main` before the Excel import is merged. If `main` has moved when executing, rebase first; the Recurring list page then carries the import buttons, keep them.

## Review Focus

1. **Month with no expense / category with a negative total** — no division by zero, no broken SVG; donut replaced by « Aucune dépense ce mois-ci », negative category listed without a slice plus « Total du foyer : X ». → Task 2 `Donut_EmptyOrNegative`, Task 3 `Home_NoExpense_ShowsEmptyMessage`.
2. **Flat or single-point curve, negative balances** — axis still has height (±100 € around a flat value), zero line drawn when a value is negative, one point drawn as a dot. → Task 2 `Line_FlatSeries`, `Line_SinglePoint`, `Line_NegativeIncludesZero`.
3. **Home page without JavaScript / via htmx** — month links keep a real `href`; htmx attributes target the content block; the full page is still returned. → Task 3 `Home_MonthLinks_WorkWithAndWithoutHtmx`.
4. **Account not started** — card shows « — », no variation, no NaN; curve has no point for those months. → Task 3 `Home_NotStartedAccount_ShowsDash`, Task 4 `Forecast_CurveSkipsNotStartedMonths`.
5. **Menu on every page, including /Setup before profiles exist** — dropdowns render, active entry highlighted, no exception. → Task 1 `Layout_GroupsAndActiveState`, existing `Setup_page_renders_on_empty_database`.

---

### Task 1: Theme, font and grouped menu

**Files:**
- Create: `src/BudgetFoyer.Web/wwwroot/lib/inter/` (woff2 + `LICENSE`), `src/BudgetFoyer.Web/wwwroot/css/theme.css`
- Modify: `src/BudgetFoyer.Web/Pages/Shared/_Layout.cshtml`, `src/BudgetFoyer.Web/wwwroot/css/site.css` (only to drop rules the theme replaces)
- Test: `tests/BudgetFoyer.Tests/LayoutTests.cs`, `tests/BudgetFoyer.Tests/StackTests.cs`

**Interfaces:**
- Produces CSS classes later tasks use: `.bf-card` (white block, border, radius 16, padding 22), `.bf-card-title` (17 px, 600), `.bf-muted` (secondary colour), `.bf-up` / `.bf-down` (green/red text), `.bf-banner` (light blue `#EEF2FD` band, text `#1E3FB0`), `.bf-page-title` (28 px bold); Bootstrap variables overridden in `theme.css` (`--bs-body-bg`, `--bs-body-font-family`, `--bs-primary`, `--bs-border-radius`…) so existing tables, forms and buttons pick up the look.
- Font: Inter variable (latin) from npm `@fontsource-variable/inter` (`npm pack`, copy `files/inter-latin-wght-normal.woff2` and the licence), `@font-face` in `theme.css`, fallback `system-ui, sans-serif`.
- Menu (spec "Menu"): brand « Budget foyer »; **Accueil**; **Comptes** dropdown (Compte commun, Compte de {A}, Compte de {B}); **Dépenses** dropdown (Dépenses habituelles, Dépenses exceptionnelles, Totaux réels); **Revenus**; **Contributions**; **Prévisionnel**; **Profils** right-aligned. Bootstrap `navbar-expand-lg` with toggler. Active entry: `active` class + `aria-current="page"`; a dropdown parent is active when the current page path starts with `/Comptes` (Comptes) or is `/Recurring…`, `/Exceptional…`, `/Actuals…` (Dépenses).

- [ ] **Step 1: Write the failing tests**
```csharp
[Fact] public async Task Layout_GroupsAndActiveState()   // GET /Comptes?account=A: nav contains "Accueil", "Comptes", "Dépenses", "Compte de Alice", "Totaux réels"; the Comptes toggle carries class "active"; Accueil does not
[Fact] public async Task Layout_HomeActive()              // GET / → Accueil link has aria-current="page"
[Fact] public async Task Theme_And_Font_Are_Served()      // /css/theme.css and /lib/inter/... .woff2 → 200; layout links theme.css; no "fonts.googleapis" anywhere in the page
```
- [ ] **Step 2: Run** `dotnet test --filter "FullyQualifiedName~LayoutTests|FullyQualifiedName~StackTests"` — Expected: FAIL.
- [ ] **Step 3: Implement** the font copy, `theme.css`, the new layout.
- [ ] **Step 4: Run** `dotnet test` — Expected: all pass (retarget nav-text assertions only if needed).
- [ ] **Step 5: Commit** `git add -A src tests && git commit -m "feat: theme, local Inter font and grouped menu"`

---

### Task 2: Chart geometry

**Files:**
- Create: `src/BudgetFoyer.Web/Charts/ChartPalette.cs`, `src/BudgetFoyer.Web/Charts/DonutChart.cs`, `src/BudgetFoyer.Web/Charts/LineChart.cs`
- Test: `tests/BudgetFoyer.Tests/ChartTests.cs`

**Interfaces:**
```csharp
namespace BudgetFoyer.Web.Charts;
public static class ChartPalette
{
    public static string ForCategory(IReadOnlyList<Category> allCategories, int categoryId); // position by Id, modulo 7
    public static string ForAccount(Account account);
}
public record DonutPart(string Label, decimal Amount, string Color);
public record DonutSlice(string Label, decimal Amount, string Color, int Percent, double Dash, double Offset);
public record DonutModel(IReadOnlyList<DonutSlice> Slices, IReadOnlyList<DonutPart> Negatives, decimal Total, double Circumference)
{ public bool IsEmpty => Slices.Count == 0; }
public static class DonutChart { public static DonutModel Build(IReadOnlyList<DonutPart> parts, double radius = 70); }

public record LineSeries(string Name, string Color, IReadOnlyList<decimal?> Values);
public record LinePoint(double X, double Y, decimal Value, string Label);
public record LineSeriesModel(string Name, string Color, IReadOnlyList<LinePoint> Points) { public string Polyline { get; } } // "x,y x,y" (invariant culture)
public record LineTick(double Y, string Label);
public record LineChartModel(IReadOnlyList<LineSeriesModel> Series, IReadOnlyList<(double X, string Label)> XLabels, IReadOnlyList<LineTick> YTicks, double? ZeroY, double Width, double Height);
public static class LineChart { public static LineChartModel Build(IReadOnlyList<string> xLabels, IReadOnlyList<LineSeries> series, double width = 600, double height = 240); }
```
Rules (spec "Précisions"): slices only for `Amount > 0`, in input order; `Total` = Σ slices; `Percent` = rounded share of `Total`; `Dash` = share × circumference, `Offset` = −(Σ previous dashes); parts with `Amount < 0` go to `Negatives`; `Amount == 0` dropped. Line: y range = [min(0, min values), max(0, max values)] with 10 % margin, flat range → value ± 100; null values skipped (no point); `ZeroY` set only when the min value < 0; 4–6 Y ticks labelled with `Fr.Money` rounded to whole euros; point `Label` = "{series} — {x label} : {Fr.Money(value)}"; all doubles formatted with `CultureInfo.InvariantCulture` in `Polyline`.

- [ ] **Step 1: Write the failing tests**
```csharp
[Fact] public void Palette_CategoryColourStableAcrossMonths()  // categories ids 1..8 → id 1 "#2F5BEA", id 8 "#2F5BEA" (wraps), id 3 "#E8873A"
[Fact] public void Donut_SlicesPercentAndOffsets()            // 950/600/450/150/90/60 → Total 2300, percents 41/26/20/7/4/3, offsets cumulative negative, Σdash ≈ circumference
[Fact] public void Donut_EmptyOrNegative()                    // [] → IsEmpty; [(A,100),(B,-20),(C,0)] → 1 slice 100 %, Negatives = [B], Total 100
[Fact] public void Line_ScalesAndSkipsNulls()                 // series [null, 100, 200] → 2 points; higher value has smaller Y
[Fact] public void Line_FlatSeries()                          // [500,500,500] → distinct top/bottom ticks, all points same Y strictly inside the plot
[Fact] public void Line_SinglePoint()                         // one non-null value → 1 point
[Fact] public void Line_NegativeIncludesZero()                // [-200, 300] → ZeroY not null, between the two points' Y
[Fact] public void Line_PolylineUsesInvariantCulture()        // under fr-FR culture, Polyline contains "." not ","
```
- [ ] **Step 2: Run** `dotnet test --filter FullyQualifiedName~ChartTests` — Expected: build errors.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test` — Expected: all pass.
- [ ] **Step 5: Commit** `git add -A src tests && git commit -m "feat: chart geometry for donut and line charts"`

---

### Task 3: Home page (mockup A)

**Files:**
- Modify: `src/BudgetFoyer.Web/Pages/Index.cshtml(.cs)`
- Create: `src/BudgetFoyer.Web/Pages/Shared/_Donut.cshtml` (model `DonutModel`)
- Test: `tests/BudgetFoyer.Tests/DashboardTests.cs`

**Interfaces:**
- Consumes: Task 1 classes, Task 2 `DonutChart`, `ChartPalette`; `AccountCalculator.ForMonth(...)` (`Opening`, `Closing`), `AccountCalculator.HasOpening`, `BudgetCalculator.ForMonth(...).Lines` (`CategoryLine.Total`), existing `SettlementText`.
- Page model gains: `IReadOnlyList<AccountCard> Cards` with `record AccountCard(string Key, string Title, string Color, decimal? Closing, decimal? Variation, bool NoOpening)` (`Variation = Closing − Opening` when started, else null), `DonutModel Donut` (one part per budget line: category name, `Total`, palette colour), `decimal Remaining` (= existing `Balance`).
- Layout (spec "Accueil" + "Maquette en texte"): `<div id="home-content">` wrapping everything below the menu; title « {Mois} {année} » in French (`.bf-page-title`) with « ← {mois précédent} » / « {mois suivant} → » links, each with `href="?month=yyyy-MM"` AND `hx-get` (same URL), `hx-select="#home-content"`, `hx-target="#home-content"`, `hx-swap="outerHTML"`, `hx-push-url="true"`; visually-hidden `<h2>Soldes de fin de mois</h2>`; three cards (title, closing or « — », `+ x ce mois` / `− x ce mois` in `.bf-up`/`.bf-down`, `*` + footnote « * Sans solde de départ : calculé à partir de 0. » as today), each card a link to its account page; `.bf-banner` with `SettlementText`; « Où part l'argent » card with `_Donut` or « Aucune dépense ce mois-ci », legend with amounts, negatives listed and « Total du foyer : {TotalExpenses} » when any; « Le mois en bref » card (Revenus du foyer, Dépenses du foyer, Reste coloured); `<details>` « Voir le détail par catégorie » holding the existing category table; existing quick links kept below.

- [ ] **Step 1: Write the failing tests** (keep existing DashboardTests green; retarget only moved text)
```csharp
[Fact] public async Task Home_ShowsCardsWithVariation()        // A income 3000, contrib 1000 in current month → card "Compte de Alice" with "+ 2 000,00 € ce mois"
[Fact] public async Task Home_NotStartedAccount_ShowsDash()     // no data for B → B card "—" and no "ce mois" in that card
[Fact] public async Task Home_DonutMatchesHouseholdTotal()      // two categories → svg role="img" present, legend amounts, centre total == Budget.TotalExpenses formatted
[Fact] public async Task Home_NoExpense_ShowsEmptyMessage()     // "Aucune dépense ce mois-ci", no <circle
[Fact] public async Task Home_MonthLinks_WorkWithAndWithoutHtmx() // prev link has href="?month=…" (or /?month=…) and hx-get, hx-target="#home-content", hx-push-url="true"; GET with header HX-Request: true still 200 and contains id="home-content"
[Fact] public async Task Home_DetailTableInDetails()            // "<details" + "Voir le détail par catégorie" + an existing category row
```
- [ ] **Step 2: Run** `dotnet test --filter FullyQualifiedName~DashboardTests` — Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test` — Expected: all pass.
- [ ] **Step 5: Commit** `git add -A src tests && git commit -m "feat: home page with balance cards and spending donut"`

---

### Task 4: Forecast balance curve

**Files:**
- Modify: `src/BudgetFoyer.Web/Pages/Forecast.cshtml(.cs)`
- Create: `src/BudgetFoyer.Web/Pages/Shared/_LineChart.cshtml` (model `LineChartModel`)
- Test: `tests/BudgetFoyer.Tests/ForecastTests.cs`

**Interfaces:** Consumes Task 2 `LineChart.Build`, `ChartPalette.ForAccount`; `ForecastRow.BalanceCommon/BalanceA/BalanceB`. X labels = abbreviated French month names (`MMM` in `Fr.Culture`, e.g. « déc. »). Series names « Compte commun », « Compte de {A} », « Compte de {B} ». Card « Soldes des comptes sur 12 mois » above the existing table (table unchanged), legend with account colours, zero line when present, each point a small circle with `<title>` = point label.

- [ ] **Step 1: Write the failing tests** — `Forecast_ShowsCurveWithThreeSeries` (three `<polyline` with the three account colours, aria-label present), `Forecast_CurveSkipsNotStartedMonths` (B starts in month 4 of the window → B's series has 9 point circles), `Forecast_TableStillThere` (existing column headers present).
- [ ] **Step 2: Run** `dotnet test --filter FullyQualifiedName~ForecastTests` — Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test` — Expected: all pass.
- [ ] **Step 5: Commit** `git add -A src tests && git commit -m "feat: 12-month balance curve on the forecast page"`

---

### Task 5: Restyle the remaining pages

**Files:**
- Modify: `.cshtml` of `Comptes/Index`, `Recurring/{Index,Edit,Import if present}`, `Exceptional/{Index,Edit}`, `Incomes/{Index,Edit}`, `Contributions/Index`, `Actuals/Index`, `Profils`, `Setup`, `Error`
- Test: `tests/BudgetFoyer.Tests/LayoutTests.cs`

**Interfaces:** markup only, no page-model changes: page title with `.bf-page-title`, content blocks wrapped in `.bf-card`, tables `table align-middle` inside the card, forms with `form-label`/`form-control`/`form-select`, primary actions `btn btn-primary`, secondary `btn btn-outline-secondary`, danger `btn btn-outline-danger`. Account pages: the three account colours as a small dot before the title. Text content, field names and routes unchanged.

- [ ] **Step 1: Write the failing test** — `AllPages_UseThemeCards` (theory over `/Comptes?account=Common`, `/Recurring`, `/Exceptional`, `/Incomes`, `/Contributions`, `/Actuals`, `/Profils`, `/Forecast`, `/`: each 200 and contains `bf-card` and `bf-page-title`).
- [ ] **Step 2: Run** `dotnet test --filter FullyQualifiedName~LayoutTests` — Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test` — Expected: all pass, no warnings.
- [ ] **Step 5: Commit** `git add -A src tests && git commit -m "feat: apply the theme to every page"`; add one README line about the charts in the same commit.
