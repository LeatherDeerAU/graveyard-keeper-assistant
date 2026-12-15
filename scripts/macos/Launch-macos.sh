#!/bin/sh
set -eu
keeper_game_root="${KEEPER_GAME_ROOT:-$HOME/Library/Application Support/Steam/steamapps/common/Graveyard Keeper}"
cd "$keeper_game_root"
if [ ! -f run_bepinex.sh ]; then
    printf '%s\n' 'Install BepInEx 5 for macOS in the game directory first.' >&2
    exit 1
fi
exec /bin/sh ./run_bepinex.sh './Graveyard Keeper.app'
