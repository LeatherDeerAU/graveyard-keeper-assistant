# Operate the notebook in a disposable macOS session

Start the launcher from the Assistant checkout. Use a matching `.dat` and `.info` copy, a trusted local Agent DLL and a new report directory. The regular macOS capture sandbox copies the game and slot, keeps the window inactive, and denies audio output. The operator session also launches Unity with `-noaudio`.

```sh
export SDKROOT="$(xcrun --sdk macosx26.5 --show-sdk-path)"
./keeper-qa --single --operator --agent-plugin "$AGENT_DLL" \
  --after "$RUNTIME_DLL" --assistant-loader "$LOADER_DLL" \
  --save "$QA_COPY" --sandbox-parent "$QA_TEMP" --output "$RUN"
```

Use a separate terminal or local agent for the operator. Read the PNG named by `image` and pick a goal using what the notebook shows. The notebook starts in the recipe catalogue. Choose the visible buttons and use the plan shown in the notebook to decide whether to proceed.

```sh
python3 tools/ui-review/capture/notebook_operator.py "$RUN" show
python3 tools/ui-review/capture/notebook_operator.py "$RUN" press "$FRAME" "$BUTTON"
python3 tools/ui-review/capture/notebook_operator.py "$RUN" type "$FRAME" "$FIELD" 'literal text'
python3 tools/ui-review/capture/notebook_operator.py "$RUN" scroll "$FRAME" 2
python3 tools/ui-review/capture/notebook_operator.py "$RUN" wait "$FRAME" 4
python3 tools/ui-review/capture/notebook_operator.py "$RUN" close "$FRAME"
```

Use the `frame` token and control ID from the latest response for every action. Positive scroll steps move down. The next frame includes the previous action result. If the CLI times out after publication, check `show` before returning another action. Use the notebook's own Back button to return. Closing the operator session exits the copied game, including work still running there.

`type` replaces the selected visible field through the QA text-field hook. The notebook validates the returned literal text. For keyboard diagnostics, send `focus` with the field ID, then send `key` with that focused field's new ID and `enter`, `esc`, or `tab`. The response reports whether the local IMGUI event was consumed. Unity's physical keyboard, joystick, and `Input.GetKeyDown` behavior require a separate interactive check.

The operator directory contains atomically published `latest.json`, PNGs in `frames/`, and `audit.jsonl`. The helper creates at most one `command.json` there. It accepts a narrow command object with a current frame token. Commands expire when the frame advances, or after 90 seconds. The session ends after 20 minutes or 256 command attempts. The controls come from the visible notebook body. Settings, the notebook close icon, native game menus, and physical input are outside this operator interface. Close the session with `close`.
