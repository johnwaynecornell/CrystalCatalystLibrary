# Crystal Test Explorer

Crystal Test Explorer is a NewAge desktop application for inspecting registered native tests and managed test projects, choosing a run scope and reviewing the reports. It uses the same registrations and runner as the workspace CLI.

![Crystal Test Explorer after running a native test](../docs/images/crystal-test-explorer.png)

## Start a session

1. Configure and build the NewAge workspace and CrystalCatalystLibrary in the application launch lane. Enter that lane as usual, then run `CrystalTestExplorer`. The managed build installs this launcher in the workspace's `bin`.
2. Confirm the active workspace and test configuration in the header. To change workspaces, fill in the workspace path and use **Open workspace**. **Refresh** rereads both inventories.
3. Click a test name to inspect its registration and latest result. Click the circle to choose or unchoose that test. A filled circle means chosen. The cyan row outline identifies the current inspection item. A status line identifies readiness or the most recent reported result.
4. Use **Run current**, **Run chosen** or **Run visible**. The output pane records the requested scope, then shows dispatch progress and the resulting reports.
5. Select and copy details or output as in a read-only editor. Drag either splitter to give a pane more room.

```bash
# From an entered NewAge shell after the managed build
CrystalTestExplorer --workspace "/home/developer/NewAge Workspace"

# From the workspace root using the lane wrapper
./in_this_context.sh Debug -- bash bin/CrystalTestExplorer
```

Workspace discovery uses `--workspace`, the active `NewAge` environment or an enclosing configured workspace, then the previously saved workspace if automatic discovery fails. A configured root contains `NewAgeRepo.lst`, `in_this_context.sh`, JWCEssentials and the installed `bin/newage_test_invoke.sh`. The launcher needs the matching native libraries and .NET runtime on the application launch lane even when the application can locate the workspace itself. On Windows, start from the configured NewAge Git Bash environment. Supply `--bash "C:/path/to/Git/bin/bash.exe"` for a nonstandard Git Bash install.

## Choose a run scope

- **Debug / Release** selects the runner configuration. A registration can override it, which is shown in the details pane. Prepare the selected lane and build test binaries using the normal NewAge build commands.
- **Both runners**, **Native** and **Managed** filter the displayed inventory. The text filter matches all whitespace-separated terms across names, IDs, repository, runner, labels and reported status. Use `chosen:` or `ready:` as additional filters.
- **Choose visible** adds eligible visible tests. **Clear choices** clears the whole selection. The footer shows how many choices are hidden by the filters. **Run chosen** includes those hidden choices, subject to eligibility. **Run visible** schedules only eligible tests in the displayed scope.
- **Interactive off** excludes registrations labeled interactive. Turn it on deliberately for a suitable desktop session. Tests that the backend reports unavailable stay excluded. NewAge/CTest can schedule dependencies and fixtures for selected native tests.
- **Run current** uses the inspected identity, including when it remains selected for inspection through a filter change. Refresh preserves identities that are still registered and marks existing results as predating the refresh. Changing workspaces or build configuration starts a new inventory and clears choices and results.

## Contextual actions

Right-click the workspace or search field for ordinary editing; details and execution
output offer read-only text actions. Menu / Shift+F10 invokes the focused context.
Right-click a test row to run that suite, change its chosen state, or copy its
registration identifier or exact dispatcher arguments as a shell command.
Run the copied command in Bash (Git Bash on Windows) from the accepted workspace root.
The row, not the previously inspected test, determines the request. Run is unavailable
while another operation is active, or when the registration is ineligible. The normal
scope, readiness and interactive checks still apply. Choosing remains a separate
operation from running.

Workspace selection supports both direct path entry and **Browse workspace**.
Both use the existing configured-workspace validation.

## Progress and results

The application reports dispatch progress as it arrives. Structured test results and shared batch output become available when the NewAge dispatch finishes. NewAge can combine child stdout and stderr in a batch; the app labels the report fields as supplied. A managed result describes the whole registered project. A runner-reported failure and an infrastructure error are summarized separately. The backend does not always distinguish build, test host and assertion failures in a managed result. Use the batch output to diagnose the phase.

The output editor keeps the latest 96 Ki UTF-16 code units. It follows new output by default. Scroll back or select **Pause output** to hold the displayed text while commands continue. **Follow output** loads the latest tail. The full dispatcher stdout is saved under the application's `reports` directory, with a path in the output and test detail when available. A report over 64 MiB remains on disk and the application reports the inspection limit. Reports remain available on disk after **Clear results**.

**Cancel** requests termination of the dispatcher process tree and stops further groups from starting. The application reports interruption, with any termination error in output. An interrupted report can be partial. The dispatcher wait and tree termination do not establish the status of every detached descendant. Before starting a conflicting run, check any independent services that your tests start.

## Keyboard

| Shortcut | Action |
| --- | --- |
| F5 | Refresh inventory |
| Ctrl+F | Focus the test filter |
| Ctrl+Up / Ctrl+Down | Inspect and reveal the previous or next displayed test when outside a text editor |
| Ctrl+Enter | Run chosen tests |
| Escape | Request cancellation during an active operation |
| Tab / Shift+Tab | Traverse the toolbar, list controls and working panes |
| Space or Enter | Activate a focused choice button or toolbar command |
| Ctrl+C | Copy selected editor text |

## Settings and troubleshooting

Workspace, configuration, filter text, output-follow preference and splitter ratios are saved locally. Choices and results are session state. On Linux the application uses `$XDG_DATA_HOME/CrystalTestExplorer` or `~/.local/share/CrystalTestExplorer`. On Windows it uses the user's Local AppData directory.

- If workspace discovery fails, open the configured root or rerun the NewAge configuration step to refresh installed commands.
- If native discovery reports stale configuration, rebuild that native lane using NewAge. Managed discovery describes registered projects and may report readiness before a binary has been built.
- If a test runner cannot start, inspect Execution output for missing Bash, Python, CTest or .NET. A workspace inventory that was already loaded remains visible after an incomplete refresh.
- This release runs existing test artifacts. Build-before-test stays in the CLI where its diagnostics can be inspected directly. The application uses the development workspace, including repository checkouts and registration files. A standalone `newage_collect.sh` package does not supply that workspace on its own.

See the [developer guide](../docs/CrystalTestExplorer.md) for architecture, ownership and verification.

**Browse workspace** supplies an embedded single-directory CrystalFilePicker.
Select a child directory or `.` (the accepted location), or enter a directory
path. Acceptance still passes through the existing NewAge workspace discovery
and validation; it does not start an unrelated execution pathway. Direct
workspace path entry remains available. Try a valid workspace, an unrelated
directory, cancellation, and then test discovery/execution on both platforms.
