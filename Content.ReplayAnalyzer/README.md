# replay analyzer

## what you need

- .net 10 sdk (and 9 if you're using this on replays that were compiled on dotnet 9) (i have no idea if this will work with newer versions)
- python 3 with numpy, pyqtgraph, pyqt6 (or pyside6), matplotlib, and pyyaml
- ffmpeg

## heads up

a replay can only be deserialized by the same build that serialized it. the tool downloads the matching engine  and game dlls, builds against them, and runs the worker. DLLs are cached in `Content.ReplayAnalyzer/cache/`.



# THIS PROGRAM ARBITRARLY DOWNLOADS AND EXECUTES CODE ON YOUR COMPUTER. DO NOT FEED IT REPLAYS FROM SERVERS YOU DO NOT TRUST. EXERCISE BASIC INTERNET SAFETY. DO NOT BE STUPID.

also, repeatedly clearing your DLL cache and deleting your replay db WILL chew through your storage space if you do not clean out your recycle bin. i crashed my computer doing this like a moron. don't be like me

## importing a replay

run this from the repo root:

    dotnet run --project Content.ReplayAnalyzer path/to/replay.zip


options:

| option | what it does |
|---|---|
| `--db file` | which database to write to (default `replays.db`) |
| `--interval` | how often positions get saved (1s default) |
| `--force` | force a re-import |
| `--no-raw` | don't save any component data |
| `--all-components` | save every component update. takes about 1~2 GB |
| `--ignore-hash` | try anyway if the type hash doesn't match. this WILL break literally everything |

IF YOUR REPLAY RUNS ON DOTNET 9, YOU WILL KNOW BECAUSE THE WORKER WILL WHINGE ABOUT HOW IT CAN'T TAKE ISERIALIZEABLE ARRAYS OR SOME BULLSHIT. IN CASE OF EMERGENCY GO TO THE WORKER CSPROJ AND CHANGE THE DOTNET VERSION FROM 10 TO 9.

## watching an imported replay

    python Content.ReplayAnalyzer/Scripts/replay_viewer.py path/to/replay.db

pick a replay and a grid at the top

controls:

- space: play/pause
- scroll, or `+` and `-`: zoom
- drag: move around
- `F`: fit everything on screen
- `Ctrl+F`: search by character, player, squad or prototype
- double click: follow someone even through new bodies and onto other grids
- esc: stop following
- hover over a dot to see who it is

"export video" saves an mp4 starting from wherever the play head is at whatever speed and zoom you have set.

to overlay a map image:

    python Content.ReplayAnalyzer/replay_viewer.py replays.db --image map.png --origin x,y

`--origin` is the tile position of the bottom left corner of the image. you have to line it up yourself, i suggest using the queen's roundstart location and the queen spawner for this.

icons and colors come from the `Resources` folder in your localhost. use `--resources` if it's somewhere else.

## the database

| table | contents |
|---|---|
| `replays` | replay names and metadata |
| `movement` | positions over time |
| `entities` | name, prototype, faction, state changes |
| `players` | who was controlling what and when |
| `messages` | chat and other events as json |
| `components` | deaths, squads, jobs (or everything with `--all-components`) |
| `grids` | the grids people were on |

## where stuff is

    Program.cs                  downloads, builds, and starts the worker
    Worker/                     reads the replay and writes the database
    Scripts/replay_viewer.py    im not explaining this to you bro it views the replay
    Scripts/data.py             loads stuff from the database
    Scripts/follow.py           follow mode
    icons.py                    job icons and colors
    cache/                      game and engine DLLs

## stuff to know

- if someone switches squads you only see the most recent squad they were in
- replays are stored by file name so two files with the same name count as the same one. if this happens you have Fucked Up
- old replays get old game code but the icons come from your current checkout because i am fuckign Lazy
