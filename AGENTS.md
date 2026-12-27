# Agent instructions

## Language

Issues, pull requests and commit messages are written in **English** — title and
body. This is the collaboration surface, and keeping it English is what lets
someone who does not speak German read the backlog and work here.

German terms of art stay German: Stoppuhr, Atemschutz, Einsatz, Übung, Trupp,
Funkrufname. They are what the app says on screen and what a Kommandant says out
loud, so translating them makes the text describe a product that does not exist.
`Stoppuhr: ZURÜCKSETZEN while running loses the time` is exactly right. Quoted UI strings, wording proposed for a
screen, and log output are reproduced verbatim — never translated.

A pull request title becomes the squash-merge commit subject, so this is one
rule in both places; see [Git commits](#git-commits).

What is English is the workbench, not the product:

| English | German |
|---|---|
| issues, pull requests, commit messages | the UI and every string in it |
| `CHANGELOG.md`, the code and its comments | the German half of `README.md` |
| `CONTRIBUTING.md`, `AGENTS.md`, `SECURITY.md` | the GitHub release body |
| the bug report and feature request forms | the issue chooser, `docs/play/listing-de-DE.md` |

**Discussions are deliberately exempt — German and English are both fine there.**
A Kommandant arriving from the README or the issue chooser is routed to
Discussions in German, which is what
[`.github/ISSUE_TEMPLATE/config.yml`](.github/ISSUE_TEMPLATE/config.yml) is for.
Feedback from an Übung is worth more than the language it arrives in. Turning a
German discussion into an English issue is a maintainer's job, not a hurdle put
in front of the person who found the bug.

## Pull requests

Every PR that touches the UI includes a before/after screenshot pair,
rendered at phone size with the headless harness in
`tests/FwAssist.Acceptance.Tests`; if `gh --attach` refuses the upload, drag
the PNGs into the description in the web UI. The README's screenshots come from
`DemoFlowRenderTests`: regenerate them with `make screenshots` whenever a view
they show changes, and the Play listing's with `make play-screenshots`. **Before
rendering or attaching screenshots, read
[docs/agents/pull-request-screenshots.md](docs/agents/pull-request-screenshots.md)**:
it has the harness settings, the `gh --attach` commands and the link wrapping
that keeps images from 404ing.

## Helpers

The app is one Play listing with one helper per job. Each helper is its own
module, so it can be split into a standalone app later by packaging alone, and
each can have its own launcher icon on the phone's home screen.

**Adding a helper** touches a fixed list of places, from the module and its
views to the launcher alias, the tests and the listings. Its `Id` is lower-case
ASCII and permanent: it names the launcher alias, and renaming it removes the
icon from every home screen it was placed on. The applicationId,
`de.codeforfire.fwassist`, is permanent too. **Before adding a helper, read
[docs/agents/adding-a-helper.md](docs/agents/adding-a-helper.md).**

`HelperRegistrationTests` fails when the module list, the views and the
manifest disagree. `AutomationPropertiesTests` walks every helper's page.

**A Rechner shows its working.** Every helper that computes a result has a
`SO WIRD GERECHNET` section below it, from the first pull request on: the rule
before anything is typed, the user's own numbers worked through once they are.
A Kommandant has to be able to explain the number to the Einsatzleitung. The
lines come from a `<Name>Rechenweg` class in the helper's logic project, built
from the same constants and step methods that compute the result. Each step
starts from the rounded figure the screen shows, so every line can be
recomputed by hand. A test asserts that every result appears in the
explanation. `SandsackRechenweg` and `SchaumRechenweg` are the pattern (#103).

**A reference page** is a list of `ReferenzAbschnitt`s (`FwAssist.AppLogic.Referenz`): a
heading, keyed lines, notes and the source, with a drawing named by key where the helper has one.
A view shows them with `ctl:Referenzabschnitte` and keeps its drawings among its own resources;
it does not copy the records or the section template (#244).

A helper's view model is created once per process and kept while the user
visits other helpers, so a running timer keeps running. A helper whose state
must survive the process being killed persists it itself, through
`HelperServices.Settings` (`IHelperSettings`). Einsatz data, such as the
Hydrantenkarte's vehicle position or what is measured into a Rechner, goes through
`HelperServices.DeviceOnlySettings` instead: Android's backup copies `Settings`
into the user's Google account, and `BackupRulesTests` holds the line that it
never copies the device-only file. A Rechner names its measured fields in
`DeviceOnlyKeys`, and its module passes them on as `IHelperModule.DeviceOnlyKeys`.
`CompositionRoot.CreateShell` moves them out of `Settings` with
`HelperSettingsMigration` at every start, before any page opens, not when the
Rechner is opened (#237). The crew's own equipment, such as a Nennzugkraft,
stays in `Settings` (#226).

## Mobile

There is no desktop build. Every screen is designed for a phone in portrait
first and checked on a tablet second (`make emulator-tablet`).

- **Gloves and one hand.** Every control is at least 48 dp (`ControlHeight` in
  `Theme/Tokens.axaml`). The primary action sits at the bottom, in thumb reach.
- **Pages of a helper are tabs at the top.** A helper with several pages shows
  them as secondary tabs, text only, the selected one underlined, in the same
  place in every helper: directly under the title bar, outside the scrolling
  content. Every tab stays visible; a strip that does not fit one row at 412 dp
  takes a second. Use `Border.tabs` with `RadioButton.tab` from
  `Theme/Styles.axaml`, docked first at the top of the root `DockPanel`, and lay
  the tabs out in a `ctl:TabGrid`, not a `UniformGrid`: it takes fewer columns
  once a label's longest word no longer fits, so a label never breaks inside a
  word at a large text size (#200).
  `TabStripTests` lists every helper that has them (#100).
- **Width.** A page is at most `ContentMaxWidth` wide (640 dp, `Theme/Tokens.axaml`) and sits in
  the middle of a tablet or a phone held sideways; `ShellView` sees to that, a view does not. A
  page that needs the screen has the class `wide` and lays itself out by the size of the window,
  never by the device: the Übersicht puts its groups beside each other, the Hydrantenkarte its
  list beside the map (`Kartenanordnung`). From 1100 dp on the shell puts the list of all helpers
  beside a helper, unless its module says `NeedsWholeWidth`. `ContentColumnTests` walks every page
  (#129), `TabletLayoutTests` the wide ones.
- **A Rechner on a wide window** has the input on the right, over its buttons, and the result and
  SO WIRD GERECHNET on the left. Its page is a `Grid.rechner` with a `ctl:Rechnerseite`; the styles
  in `Theme/Styles.axaml` do the rest. There the `views:Ziffernfeld` types into its `NumberBox`es
  and the system's keyboard stays away. A form with little height left shows the pad only while a
  number is typed. `RechnerTabletTests` holds all of it: add a new Rechner to its list.
- **Container queries** take one condition each, and the later one wins: Avalonia 12 applies only
  the last of two joined by `and`. A selector inside one cannot name the container itself.
- **Daylight.** Use the token colours, and never carry meaning by colour alone.
- **Light and dark.** DARSTELLUNG in Einstellungen is SYSTEM, HELL or DUNKEL (`ThemeSection`), and
  SYSTEM follows the phone. Every colour is a key of `Theme/Palette.Dark.axaml` and
  `Theme/Palette.Light.axaml`, which hold the same keys, and a view takes it through
  `DynamicResource`, never `StaticResource` and never a hex value, or it keeps its colour while
  the page around it changes. What has a colour of its own keeps it in both: a hazard sign, a
  zone of the Dekon-Platz (`Zone…Brush`), the map. `LightThemeTests` and `ThemeContrastTests`
  hold both palettes to the same contrast (#167).
- **Font size.** Android's font size multiplies SCHRIFTGRÖSSE (`TextSizeSection.Scale`, up to
  200 %). A `FontSize` takes a step of the type ramp through `DynamicResource`, a button or row
  gets a `MinHeight`, never a `Height`, and a label wraps. `RENDER_FONTSCALE=1.3` renders every
  page at that size (#129).
  No step of the ramp is below 11, a label or section title not below 12, and `TypeScale` holds
  the 11 at KLEIN.
  A drawing is the exception: its labels stand at fixed places in a `Canvas` and keep a fixed
  size. It sits in a `DrawingScroller` (`FwAssist.Ui.Controls`), which shows the whole drawing
  larger by the same scale and lets it scroll sideways once it is wider than the page.
- **Motion.** Android's "Animationen entfernen" reaches the shell as `ShellViewModel.ReduceMotion`,
  and `ShellView` then has the class `reduce-motion`. A new `Transitions` in the theme, or a
  Fluent part that fades or slides on its own, gets its line under that class at the end of
  `Theme/Styles.axaml`; `ReducedMotionTests` walks every page and fails otherwise (#129).
- **No hover, no right click, no keyboard shortcuts.** Nothing may depend on
  them. A long press is not discoverable either; use a visible button.
- **The soft keyboard** lies over the window: Android draws the app edge to edge and
  `adjustResize` no longer shrinks it. `ShellView.MakeRoomForKeyboard` ends the page where the
  keyboard begins. A form scrolls, so the field being typed into stays visible (#129).
- **Offline.** A helper works without a network unless that is its purpose,
  and then it says so on screen.
- **Back.** The arrow in the title bar goes to the overview. The system Back
  gesture returns to the overview from a helper opened there, and leaves the
  app from a helper opened by its own icon (`ShellViewModel.HandleSystemBack`).
  Before either, it closes what the helper has open on its page, one thing at a time
  (`IHelperPage.TryGoBack`): on the Hydrantenkarte the Richtungspfeil, then the
  map's sources, then a hydrant's card (#261).
  From Einstellungen opened by a helper at the KARTENPAKETE (`HelperServices.OpenMapPacks`), it
  returns to that helper (#215).
  The app's own icon always lands on the overview.
- **Process death.** Android kills a background app without warning. State the
  user would miss is persisted, never only held in a view model.
- **Screen on.** What has to be seen without a touch, such as the Richtungspfeil
  or a running Stoppuhr, holds the screen through `HelperServices.Awake`
  (`IScreenAwake`) and lets it go the moment that ends. Nothing holds it for
  good: a Stoppuhr left running lets go after half an hour (#129).
- **Time** comes from the clock, never from counting ticks: a phone that sleeps
  through a minute must show the right time when it wakes (`StopwatchState`).
- **Check it on a device.** The headless tests cannot see Activity lifecycle
  problems. Before a release, run `make apk ABI=android-x64`, install it on the
  phone emulator and go through Back, relaunch and the launcher icons by hand.

## Material Design

Every screen follows [Material 3](https://m3.material.io/) as far as Avalonia 12 with the Fluent
theme allows: layout, touch targets, typography roles, colour roles, states, motion, components and
accessibility. Where Avalonia cannot do what Material asks, get as close as the theme tokens allow
and name the gap in the pull request.

A concrete rule in this file wins over Material, because it encodes what an Einsatz needs: gloves,
daylight, TalkBack. Material fills everything those rules leave open. These deviations are
deliberate, so nobody "fixes" them:

- **Upper-case button labels** (`START`, `ZURÜCKSETZEN`), not Material 3's sentence case.
- **Our own fonts**, Oswald, Barlow and JetBrains Mono, not Roboto.
- **Our own palette**, not dynamic colour (Material You): the two palettes are held to a contrast,
  and a hazard sign or a zone of the Dekon-Platz keeps its colour.
- **No hover, right click or long press**, even where Material offers them (see [Mobile](#mobile)).

Material's concepts map onto what the theme already has. Extend these, do not build a parallel set:

| Material 3 | Here |
|---|---|
| Minimum touch target 48 dp | `ControlHeight` in `Theme/Tokens.axaml` |
| Type scale | the `FontSize…` ramp, through `DynamicResource` |
| Colour roles (surface, primary, error, outline) | `Theme/Palette.Dark.axaml`, `Theme/Palette.Light.axaml`: `Surface…`, `Signal…`, `Error…`, `Hairline`, `BorderStrong` |
| State layers (pressed, focus, selected) | `PressedBrush`, `FocusBrush`, `SelectionBrush` |
| Shape | `RadiusSm`, `RadiusMd`, `RadiusLg` |
| Elevation | `PanelShadow`, `OverlayShadow` |
| Primary tabs | `Border.tabs` with `RadioButton.tab` (see [Mobile](#mobile)) |
| Reduced motion | the `reduce-motion` class |

There is no Material theme package for Avalonia in this app (no `Material.Avalonia`): it would be a
third-party dependency and would end the shared look with Lagebuch. A change to that is its own
decision, in its own pull request.

## Git commits

All commits must be:
- Semantic / Conventional Commits: subject starts with `feat:`, `fix:`,
  `docs:`, `style:`, `refactor:`, `perf:`, `test:`, `build:`, `ci:`, `chore:`
  (optionally scoped, e.g. `fix(backgroundjob):`)
- DCO signed-off: always pass `-s` to `git commit`
- Cryptographically signed, SSH or GPG: always pass `-S`, or set
  `commit.gpgsign = true`
- Written in English, subject and body — a squash-merge makes the pull request
  title the commit subject, so it is one rule; see [Language](#language)

The last two are project requirements, not local conventions — `main`'s branch
protection rejects a pull request carrying an unsigned commit, and the DCO
check fails one missing a `Signed-off-by` trailer. Neither can be merged past.
[`CONTRIBUTING.md`](CONTRIBUTING.md#signing-your-commits) has the setup and the
recovery recipe for a branch already pushed.

Signing in the sandbox: SSH signing (`gpg.format = ssh`) needs the SSH key,
which the command sandbox blocks — inside the sandbox `git commit` silently
produces an unsigned commit despite `commit.gpgsign = true`, and you find out
only when the merge is blocked. Run signing commits with the sandbox disabled
and verify before pushing with:

```bash
git cat-file commit HEAD | grep gpgsig
```

That check covers SSH signatures too: git stores them in the same `gpgsig`
header, so the absence of that header means the commit is unsigned whichever
format you use.

## Git push

NEVER push directly to `master` or `main`. Always use a feature branch and
open a PR. Absolute rule, no exceptions.

## GitHub Actions workflows

Third-party actions are pinned to the full commit SHA of their latest release,
never a movable tag, and every workflow passes `zizmor`. **Before editing a
workflow or composite action, read
[docs/agents/github-actions.md](docs/agents/github-actions.md).**

## Avalonia docs MCP

`.mcp.json` configures Avalonia's free, hosted
[Build MCP](https://docs.avaloniaui.net/tools/ai-tools/build-mcp) as
`avalonia-docs`. Claude Code asks once to approve it, as it does for every
project-scoped server. Use it — `lookup_avalonia_api`,
`search_avalonia_docs`, `get_avalonia_expert_rules` — before writing XAML or
reaching for a control API: this app is on Avalonia 12, much of what a model
remembers is Avalonia 11, and a deprecated member only fails a full rebuild
(see [Static analysis](#static-analysis)).

Avalonia's DevTools and Parcel MCP servers are deliberately not configured:
they need a paid Avalonia Plus licence, which a contributor cannot be expected
to have. For looking at a rendered view, the headless harness under
[Pull requests](#pull-requests) does the job.

## Architecture

These sections hold the standards you would otherwise have to ask for with an
"act as a senior .NET architect / security engineer" prompt. They are the
defaults for every change. Where the codebase already solves a problem one way,
use that way. Consistency beats a locally cleverer idea.

Dependencies point one way, and nothing may invert them:

- `Core` references nothing. It is Lagebuch's `Domain`: values and rules any
  helper may share, such as `Formatting`.
- `AppLogic` holds the shell's view models and the service seams (`ITicker`,
  `ILauncherIcons`, `IHelperSettings`, `IHelperModule`) and has **no Avalonia
  reference**, which is what makes it testable without a UI.
- `Ui` holds the Avalonia `App`, the theme and the shell's views. It is a plain
  `net10.0` library so the headless tests can load it.
- A helper is two projects under `src/Helpers/<Name>/`: `FwAssist.Helpers.<Name>`
  (its rules and view models; references `Core` and `AppLogic` only) and
  `FwAssist.Helpers.<Name>.Ui` (its views; references the first and `Ui`).
  **A helper never references another helper.** What two helpers share moves
  down into `Core`, `AppLogic` or `Ui`.
- `Composition` is the one project that knows every helper.
- `App.Android` is a thin host.

A project reference that breaks this order needs a reason in the PR.

- **View models** live in `src/FwAssist.AppLogic/ViewModels/`, or in the
  helper's own project.
  - Write them as `sealed partial` classes over CommunityToolkit.Mvvm's
    `ObservableObject`, using `[ObservableProperty]` and `[RelayCommand]`.
  - They never touch `Dispatcher.UIThread`. Drive timers through `ITicker`. A
    helper that has to marshal from a background thread copies Lagebuch's
    `IUiDispatcher` seam into `AppLogic` rather than inventing another.
- **No DI container.** Wiring is by hand, through constructor injection, in
  `src/FwAssist.Composition/CompositionRoot.cs` and `MainActivity.cs`. A helper
  gets its platform services through `HelperServices`.
  
  An optional dependency is a nullable constructor parameter with a default,
  e.g. `uiDispatcher ?? new ImmediateUiDispatcher()`. Do not introduce
  `ServiceCollection`.
- **Time is injected** as a `TimeProvider`. Never read `DateTime.Now` or
  `DateTimeOffset.Now` directly; `MainActivity` passes `TimeProvider.System`.
- **Types:**
  - Non-view classes are `sealed`.
  - Domain values are `sealed record`s.
  - Persisted state comes back through a `Rehydrate` factory, not public
    setters.
- **Smallest change that fits.**
  - Extend the existing pattern before inventing an abstraction.
  - Add an interface only when there is a second implementation, and a test
    double counts as one.
  - No speculative generality, and no drive-by refactors in a feature PR.

## C# and .NET

The analyzers already enforce formatting and naming. The rules below are about
what they cannot see.

- **Nullability is real.**
  - Never add `#nullable disable`.
  - Never use `!` to silence a warning. Fix the flow, or annotate it with
    `[MaybeNullWhen]` or `[NotNullWhen]`.
  - Public entry points start with `ArgumentNullException.ThrowIfNull`.
- **Failure has three shapes here.** Pick one of them; do not bring in a
  `Result<T>` library.
  - `bool TryX(..., out T)` with `[MaybeNullWhen(false)]`.
  - A nullable return whose `null` is documented.
  - A typed exception, such as `CertificateChangedException`.
- **Failures surface, they are not logged.** There is no logging framework.
  - A failure becomes a bound German status or error property on the view
    model, as `SettingsViewModel.Error` does.
  - A `catch` that ends in neither that nor a rethrow is a bug.
- **Async:**
  - No `async void` outside event handlers.
  - No `.Result` or `.Wait()`. The one audited exception is the Exit hook in
    `Program.cs`.
  - Write deliberate fire-and-forget as `_ = Task`, and only where the failure
    surfaces somewhere else.
  - No `ConfigureAwait(false)`: CA2007 is off because continuations must stay
    on the UI context.
  - New I/O or network APIs take `CancellationToken cancellationToken =
    default` and pass it on.
- **Culture:**
  - Anything the user reads is formatted through the fixed `de-DE` culture in
    `src/FwAssist.Core/Formatting.cs`.
  - Anything persisted or sent over the wire uses `InvariantCulture`.
  - Keys and identifiers compare with `StringComparison.Ordinal`.
- **Dispose deterministically.** Use `using` or `await using` for every
  `IDisposable` you own — never a manual `.Dispose()` in a `finally`; see
  *Static analysis* below.
- **Packages:**
  - Versions live in `Directory.Packages.props` (central package management).
    Never put a `Version` on a `PackageReference` in a `.csproj`.
  - Only `FwAssist.Acceptance.Tests` keeps its own nested props file (the
    xunit.v3 stack). The Android head's packages live in the root file on
    purpose, so Dependabot's Avalonia group moves `Avalonia.Android` with
    `Avalonia`: Lagebuch's separate file left it on 12.1.1, which hangs.
  - Every project except the Android head commits a `packages.lock.json`, and
    CI restores with `--locked-mode`. A package change commits every lock file
    `dotnet restore --force-evaluate` rewrites; CI fails with `NU1004`
    otherwise.
  - A Dependabot NuGet bump needs that by hand. Dependabot rewrites only the
    lock file of the project that references the package directly, while
    every project that gets it through a project reference pins it as a
    `CentralTransitive` entry too (lagebuch #642). Run `dotnet restore FwAssist.sln
    --force-evaluate` on its branch and push the result as a signed,
    signed-off commit.
  - A new dependency must earn its place in the PR description: it is
    maintained, it is licence-compatible, and its transitive tree is small.

## Avalonia UI

Use the `avalonia-docs` MCP described above before reaching for an API from
memory. The rules below are the ones this app has learned the hard way.

- **Compiled bindings are on by default.**
  - Every `.axaml` declares `x:DataType`.
  - `x:CompileBindings="False"` needs a comment saying why.
- **Code-behind is view-only.** It may handle focus and forward events to
  commands. No state and no decisions live in `.axaml.cs`; anything a test
  should cover belongs in the view model.
- **UI text is German and inline.** There are no `.resx` files.
  - Keep wording short and imperative. It is read on a phone, outdoors, often
    with gloves on.
  - Button labels are upper case, as in Lagebuch: `START`, `ZURÜCKSETZEN`.
- **Accessibility:** every icon-only or otherwise text-less control gets an
  `AutomationProperties.Name`. `AutomationPropertiesTests` holds the line.
  - **What changes is said, not marked.** Avalonia's Android backend passes neither
    `AutomationProperties.LiveSetting` nor `HeadingLevel` on to TalkBack (checked up to 12.2.1).
    A result, an error or a status is therefore announced by the view model through
    `HelperServices.ScreenReader` (`IScreenReader`); `AnnounceChanges` and `AnnounceRechner` are
    the two ways in. Never read out what changes every second.
  - **Headings.** The page title is level 1 and a `TextBlock.overline` level 2, through the theme.
    The label of a field looks the same and is none: give it `Classes="overline label"`.
  - **Order.** A screen reader walks the tree as written, so the page is written before a bar
    under it: a `Grid` with rows, not a `DockPanel` with the bar docked first.
  - **One stop per control.** The content of a control with an `AutomationProperties.Name`, such as a
    chip, a row, a tile or a drawing, goes into a `ctl:SilentContent`. Otherwise TalkBack stops on
    each text inside and says it again. `AccessibilityView="Raw"` does not reach Android. A named
    control that is not a button needs a `Background`; `Transparent` will do.
    `AutomationPropertiesTests` walks every page and touches every label the way Android does (#225).
- **Layout traps that have shipped before:**
  - **Content-sized columns over virtualized lists.** A column with
    `MaxWidth` and `HorizontalAlignment="Center"` that contains a
    virtualizing list changes width while the user scrolls. Use `Stretch`
    instead.
  - **`Transparent` gradient stops.** A stop at `Transparent` fades through
    grey. Fade to a zero-alpha stop of the same hue, as `SignalFadedColor`
    in `Theme/Tokens.axaml` does.
  - **Ragged `Auto` columns.** Row `Grid`s inside an `ItemsControl` do not
    share `Auto` widths. Use `Grid.IsSharedSizeScope` with a
    `SharedSizeGroup`.
- **Platform APIs stay in the head.** Anything Android-specific goes behind a
  service interface in `AppLogic`, implemented in `App.Android` and by a test
  double, the way `ILauncherIcons` is. Views never call Android.

## Security

**Threat model.** Two inputs cross a trust boundary today, both downloaded on
request through the `INTERNET` permission. The Hydrantenkarte's Kartenpakete, and
the road graph built with each (a download of its own), are checked by
`RegionPackLibrary` (https only, size caps, SHA-256, fixed file names, and a graph
only for the installed edition of its pack), and the graph is read by `RoadGraphFile`: read-only, every
value bound, edges and points capped. The Dokumente helper's Nextcloud share comes from any Wehr's own server
and is checked by `NextcloudShareLink`, `DavMultistatus`, `ShareLibrary` and `ShareShelf`:
https only, no redirects followed, caps on every listing, file, file and folder
count and the total, every href decoded and confined to the share (a listing
with a rejected entry fails the sync and keeps the old copy), local names hashed
from share, path, ETag and size, and only PDF, raster image and video files (`DocumentTypes`, no SVG)
downloaded or handed to a viewer. The copy lives in `documents/`, one folder per Wehr (at most five), which is excluded
from Android's backup, and the `FileProvider` that hands a file to the viewer
serves that folder alone. The Dokumente use .NET's `SocketsHttpHandler` (Android's handler refuses
PROPFIND): TLS is validated through Android's trust store, https is enforced by
`NextcloudShareLink`, not by the cleartext flag, and Android's system proxy is not used. The location permission feeds the Richtungspfeil while it is on
screen, and the Mein Standort button, STANDORT ÜBERNEHMEN and the opening of the map without a
vehicle position (only once the permission is granted) until they have one fix; the position is
personal data and is never sent. It is stored in one case only: STANDORT ÜBERNEHMEN keeps the one fix as
the vehicle's position, in `DeviceOnlySettings`, until the user deletes or moves it. The Richtungspfeil's way to the hydrant is computed on
the phone from the pack's road graph, so the position does not leave it for that either. The camera feeds only the Dokumente helper's QR scanner
(`ScanActivity`, not exported) while it is open: its frames stay in memory and are never written,
logged or sent, and the decoded text is hostile input, capped at 2048 characters by
`QrFrameDecoder` and parsed by `NextcloudShareLink` exactly like a typed link. Beyond that the app
reads no file and receives no intent except its own launcher icons and the scanner's result. The
one intent a helper sends besides the viewer's is `ACTION_DIAL`, from the ZMZ and from TUIS: a fixed
number from `Zmzinhalte` or `Tuisinhalte`, built by `TelUri` (digits, spaces and a leading `+` only,
so no USSD code), through `IPhoneDialer`; the user still presses call, so it needs no permission. A helper that imports a file, shares data or
talks to the network brings the rules below with it. Treat any such input as
hostile. Data a helper records about people at an Einsatz is personal data, so
confidentiality is a requirement, not a nice-to-have.

- **Permissions.** Every `<uses-permission>` in the manifest needs a reason in
  the PR and a line in the Play listing's data-safety answers. What the listing
  says about the four permissions, Internet, Standort, Kamera and Vibrieren, is a
  promise. A library that brings a permission of its own is refused or replaced,
  as CameraX's `Camera.View` was for `ACCESS_NETWORK_STATE`; compare
  `aapt2 dump permissions` of the APK with `main`'s.
- **SQL.**
  - Values are always bound as `$name` parameters.
  - An identifier may be interpolated only from a compile-time schema
    constant, and the site carries a `CA2100` justification that says so.
  - Nothing that came from input ever reaches the SQL text.
- **Paths.** Beyond the `Path.Join` and sanitiser rules under
  [Static analysis](#static-analysis), a path built from outside input must be
  resolved with `Path.GetFullPath` and checked to start with the root plus a
  separator. `AttachmentTempPaths` shows the pattern.
- **Size.** Every input that crosses the trust boundary has a cap, enforced on
  both ends; Lagebuch checks an attachment against `IncidentFile.MaxSizeBytes`
  in both the view model and the host.
- **Deserialization.**
  - Use System.Text.Json only, with one shared `JsonSerializerOptions` per
    format.
  - Polymorphism goes through a closed `[JsonDerivedType]` allowlist, as on
    Lagebuch's `SyncCommand`.
  - Never use `BinaryFormatter`, Newtonsoft `TypeNameHandling`, or
    `Type.GetType` on input.
- **Network.** Only the two downloads above. A helper that adds more uses TLS only, never accepts
  any certificate (not even in a debug build), and takes anything secret from
  `RandomNumberGenerator`, never `Random`. Lagebuch's sync is the reference.
- **Launching things.**
  - A URL is validated before it is opened, and only its schemes are
    allowlisted (copy Lagebuch's `HttpUrlValidator` when the first link
    arrives).
  - A process started with `UseShellExecute = false` quotes its argument.
  - Nothing from input is ever concatenated into a command line.
- **No hand-rolled crypto.** Use BCL primitives only. Compare secret material
  with `CryptographicOperations.FixedTimeEquals`.
- **Personal data stays out of diagnostics.**
  - No names, phone numbers or Einsatz content in trace output.
  - Test fixtures and screenshots use fictional data.
  - Real Einsatz data is never committed.

## Tests

- **Tooling:**
  - xUnit with plain `Assert`, and handwritten test doubles. There is no
    mocking library and no FluentAssertions; do not add either.
  - Headless UI tests use `[AvaloniaFact]` in `FwAssist.Acceptance.Tests`.
- **Naming:** a test's name is a sentence in snake_case stating the behaviour,
  e.g. `Join_prompt_focuses_the_host_field_not_the_name_field`.
- **Bug fixes:** write the failing test first.
  - A security fix gets a test that replays the attack and shows it fail: the
    traversal name, the oversized body, the wrong PIN.
- **Time and waiting:** control time with `FakeTimeProvider` or a fixed
  `IClock`. A real `Task.Delay` or sleep in a test is a flake waiting to
  happen.

## Before you call it done

Before saying a task is finished, and again before opening a pull request,
review your whole diff through each of the following lenses. This review is the
standing replacement for the persona prompts.

**Architect**
- Does every project reference still point the way
  [Architecture](#architecture) says?
- Did I reuse the existing pattern, or invent a parallel one?
- Is every new type, interface and parameter needed by this change, not by an
  imagined future one?
- Is the diff as small as the change allows?

**Security**
- Does new input cross a trust boundary? If so, is it validated, size-capped,
  parameterized and path-contained?
- Can a failure surface to the user without leaking personal data or crashing
  the app mid-Einsatz?
- Did I add a permission, or weaken a sanitiser, even temporarily?

**UI** (when any `.axaml` changed)
- Does the view declare `x:DataType`, and do text-less controls carry
  automation names?
- Is the wording German, short, and readable with gloves on in daylight?
- Does it work at 412 dp wide, and on a tablet?
- Does it follow Material 3, or is the deviation one listed under
  [Material Design](#material-design) or named in the PR?
- Is there a before/after screenshot pair ready for the PR?

**Evidence**
- Run a clean build with `make clean ci`. An incremental build hides XAML
  deprecations. `make ci` covers everything but the Android head; build that
  with `make apk` when the head, the manifest or a resource changed.
- Run `make codeql` when the diff touches `.cs` code. A green `make clean ci`
  says nothing about CodeQL; see [Static analysis](#static-analysis).
- When a test fails, search the log for `Test Run Failed`. The tail of the log
  says `0 Error(s)` even when a test assembly failed.
- "Done" means you saw the output, not that you expect it to pass.

## Static analysis

Two tools police this code and they overlap: the build runs the .NET analyzers
at `AnalysisMode=All` plus StyleCop with `TreatWarningsAsErrors`, and CodeQL
runs the `security-and-quality` suite on every pull request. The build sees
`[SuppressMessage]` attributes and `.editorconfig` severities; CodeQL does not.
A decision recorded only in code therefore comes back as a CodeQL alert unless
it is recorded in `.github/codeql/codeql-config.yml` too.

Write code that trips neither:

- **Join paths with `Path.Join`, never `Path.Combine`.** `Path.Combine` returns
  its later argument alone once that argument turns out to be rooted, silently
  discarding the directory you meant to stay inside; `Path.Join` always
  concatenates. This is defence in depth, not a substitute for sanitising: a
  name that crosses the trust boundary — a content provider's `DISPLAY_NAME`,
  anything read back out of an imported file — still goes through a sanitiser
  first (Lagebuch's `SafeFileName.Sanitize` is the one to copy).
- **Give every `catch (Exception)` a per-member `[SuppressMessage("Design",
  "CA1031", Justification = "...")]`** that says where the failure surfaces —
  a bound error string, a documented `null` contract, an event. The build
  rejects the catch without one; the justification is also what makes CodeQL's
  duplicate finding defensible instead of an open alert nobody can explain.
- **Never dispose a local by hand — put it in `using`, even when it only
  exists on some paths** (`cs/missed-using-statement`). CA2000 is satisfied by
  a `finally { x?.Dispose(); }`, so the build never objects; CodeQL does, and
  this shape has been flagged on review again and again:

  ```csharp
  FileStream? handle = null;
  try { if (OperatingSystem.IsWindows()) handle = new FileStream(…); … }
  finally { handle?.Dispose(); }
  ```

  `using` accepts `null`, so a conditional resource is still one line:
  `using var handle = OperatingSystem.IsWindows() ? new FileStream(…) : null;`.
  When the resource has to be released *before* other cleanup in a `finally`
  runs — unlock a file, then delete its directory — a `using var` declaration
  is wrong, because it disposes at the end of the method, after the `finally`.
  Use a `using (…) { … }` block inside the `try`, so its scope ends first.
  If the block never reads the object — it only has to exist, as a file lock
  does — give `using` the bare expression, `using (cond ? new X(…) : null)`;
  naming a variable nobody reads trips `cs/useless-assignment-to-local`.
  The one exception is a method that has to hand a disposable to its caller:
  CA2000 and this query pull in opposite directions there, so return plain
  data and build the object where it is used (see `HostIdentity`, #503).
- **Leave no dead locals.** `IDE0059` is a warning here and warnings are
  errors. Use `_` for a value you do not need, including inside a tuple
  deconstruction or an `out var` call.
- **Never compare `double` or `float` with `==` or `!=`** (`cs/equality-on-floats`).
  This bites hardest in UI tests, where it is tempting to find a control by a
  layout value — `OfType<StackPanel>().First(p => p.MaxWidth == 720)`. Find
  controls by `x:Name` instead, adding the name to the `.axaml` if it has none;
  that is what `OpenErrorBanner` and `RecentFilesHint` are for. Where a number
  really is the subject, assert on it with a tolerance — xUnit's
  `Assert.Equal(expected, actual, precision: 0)`, or `Math.Abs(a - b) <= 1.0` —
  and never with `Assert.Equal(0, someDouble)`, which is an exact comparison
  wearing a method call.
- **Never type-test a value against a type it already is** (`cs/useless-type-test`).
  Neither the compiler nor the analyzers warn, so `make clean ci` passes and
  the pull request's code scanning blocks it instead. Avalonia makes this easy
  to miss, because the hierarchy is deep: every `Visual` is a `StyledElement`
  and therefore an `ILogical`, so `visual is ILogical logical` is always true
  (#555). Pass the value directly — `root.IsLogicalAncestorOf(visual)`. The
  quick proof is to delete the test and build: if it still compiles, the test
  was useless.
- **Never call an API the toolchain marks obsolete.** When the warning names
  the replacement, use it — `TextBox.Watermark` → `PlaceholderText`. On the C#
  side `TreatWarningsAsErrors` already fails the build (CS0612/0618/0619), but
  Avalonia's XAML compiler logs through MSBuild and slipped past it, so
  `Directory.Build.props` escalates `AVLN5001` separately. Note that a XAML
  deprecation only surfaces on a **full** rebuild — an incremental build skips
  the XAML compile, which is how a deprecated `Watermark` once shipped
  unnoticed. If a deprecation ever genuinely has to stand, suppress that one
  occurrence with a written justification; never widen `NoWarn`.
  A `PART_` name in a control template is not an obsolete member, so nothing
  warns when the theme renames one: Avalonia 12's Fluent `TextBox` has
  `PART_Placeholder` and `PART_FloatingPlaceholder`, and a selector still on
  `PART_Watermark` compiles and matches nothing (#129). `ThemeContrastTests`
  holds the placeholder's colour.

Nine more CodeQL queries kept coming back on code that had passed
`make clean ci`: useless casts, loss of precision, constant conditions,
reference equality on `object`, missing `readonly`, empty catch blocks,
catching `NullReferenceException` and over-complex blocks. **Before pushing
`.cs` code, read the table in
[docs/agents/codeql-alerts.md](docs/agents/codeql-alerts.md)**: it shows the
shape that trips each one and what to write instead.

**Run `make codeql` before pushing a branch that touches `.cs` code.** It runs
the pull request's CodeQL analysis on this machine: the same CodeQL bundle (read
from the action commit `codeql.yml` pins), the same `security-and-quality`
queries, the same build and the same exclusions. It fails when a result lands
on a line the branch changed, which is what the ruleset would block. A first
run takes about ten minutes; the bundle is cached under `~/.cache/fwassist-codeql`.
`scripts/codeql-results.py` is shared with CI. It drops every result in generated
code under `obj/` before upload, because `paths-ignore` cannot. Generated code
therefore never opens an alert and never needs an exclusion.

A new CodeQL alert is never left open and never dismissed without a written
reason, and a `code_scanning` ruleset rule blocks a pull request that
introduces one. Fix it in code by default. **Before excluding a query or
dismissing an alert, read
[docs/agents/codeql-alerts.md](docs/agents/codeql-alerts.md)**: it says when
each is allowed, and why `paths` cannot scope the CodeQL config here.

## Repository hygiene

Never commit `docs/superpowers/` — local tooling artifacts only. If tracked,
remove them and add to `.gitignore`.

## Changelog entries

Any PR touching `src/` adds **exactly one** English, one-sentence entry as
`changelog.d/+<slug>.<type>.md` (the leading `+` is required); CI's
`towncrier check` enforces that one exists. The file is plain prose with no
leading `- `. Never write a pull request link into it, and never edit
`CHANGELOG.md` directly. **Before writing the entry, read
[docs/agents/changelog-entries.md](docs/agents/changelog-entries.md).**

## Lagebuch

This repository started as a copy of [Lagebuch](https://github.com/CodeForFire/lagebuch)'s
stack, theme, workflows and rules, and is allowed to drift from it. A change to
the shared look (`Theme/Tokens.axaml`, `Theme/Styles.axaml`) or to a rule in
this file is worth proposing in both repositories, so the two apps keep reading
as one family. A reference written `lagebuch #123` points at that repository.
