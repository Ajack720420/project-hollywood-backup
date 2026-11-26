# Character voice lines

Diddy and the guests speak after things happen to them. The host decides who says what, picks the take, and every
player hears the same file from that character's head. The code is all in place. **A line with no files is silent**,
so you choose which lines exist by giving them audio.

## Where the files go

```
Assets/_Project/Resources/Audio/Voice/
  Diddy/<Line>/            any number of takes, any file names
  Guests/Default/<Line>/   the guest voice everyone uses
  Guests/<Character>/<Line>/   optional: one character's own voice (falls back to Default line by line)
```

- Drop the files straight into a line's folder. `.mp3`, `.wav` and `.ogg` all work, and the ElevenLabs download names
  are fine. Takes are played in a random order and the same take never plays twice in a row.
- 3–6 takes per line is plenty. Pain and effort sounds want more variety (5–8), and lines said once a match want fewer.
- To give a character their own voice, use **Tools > Project Hollywood > Voice Lines > Add Folders For Every Guest
  Character**. Folder names are the character keys in `Gameplay/SurvivorCharacters.cs` (`Nia`, `IceSpice`,
  `MalikRetailStaff`, `Aubs`, …). Delete the folders you don't use.
- **Tools > Project Hollywood > Voice Lines > Coverage Report** lists every line with its take count.
- Imports are set automatically: mono, Vorbis compression, 22 kHz on phones (`CombatPresentationImportSettings`).
- Players set the volume under **Controls & Audio > Character voices**.

## Making the takes in ElevenLabs

- Keep each take short: under about 2.5 s, and up to 4 s for Diddy's Prowl mutters. A long line sounds late and
  gets cut off by the next one.
- Leave almost no silence before the first word. Otherwise the line sounds late. When you hand the files over,
  I can trim and level them.
- Screams, grunts and pain noises usually come out better from the sound-effects generator than from text to speech.
- ElevenLabs' terms don't allow cloning a real person's voice without their permission. Build Diddy's voice with
  Voice Design, or pick one from the voice library.

## The lines

The odds and cooldowns live in `Scripts/Audio/VoiceLineRules.cs`. A line that **cuts in** stops a less important
line mid-sentence. The quotes are only a starting point: rewrite them freely.

### Diddy (`Voice/Diddy/<Line>`)

| Folder | When | Odds | Starter lines |
|---|---|---|---|
| `Spotted` | A chase starts: he has a guest in sight (10 s cooldown) | 80% | "There you are." · "Found you!" · "Where you think you're going?" · "I see you!" · "Don't run, it's just a party!" |
| `LostThem` | A chase of 3 s+ ended and they got away | **50%** (otherwise silent) | "You can't hide forever." · "Where'd you go?" · "I'll find you." · "Run all you want. The party's still on." |
| `Kill` | A guest he got is out of the game | 100% | "Party's over for you." · "Nobody leaves early." · "Should've stayed for the after-party." · "Another one." |
| `DownGuest` | 360 Deal: he put a guest on the floor (uses `Kill` until it has its own) | 100% | "Stay down." · "Let's talk business." · "Time to sign something." |
| `HitGuest` | His axe landed and they're still standing | 45% | "Gotcha!" · "Where you going?" · "That's gonna leave a mark." |
| `Stunned` | A bat, spatula, cooking oil, gadget, barricade or the Feds stunned him (cuts in) | 100% | (pain/anger) "Agh!" · "Who did that?!" · "Oh, you gonna pay for that!" |
| `TrapSprung` | A guest went flying on one of his baby-oil traps | 70% | "Watch your step!" · "Slippery, huh?" · "Baby oil gets everybody." |
| `PickUp` | 360 Deal: he picks a downed guest up | 75% | "Up you go." · "You're coming with me." |
| `Table` | 360 Deal: he sits them at a deal table | 90% | "Sign right here." · "Read the fine print later." · "Welcome to the family." |
| `Swing` | Effort as he swings the axe | 30% | short grunts ("Hngh!", "Hah!") |
| `Prowl` | Muttering while he hunts and nobody is in sight (every 24–42 s) | 60% | "Come out, come out…" · "I know you're here." · "The party's just getting started." · "Somebody's taking pictures… I don't like pictures." |
| `Shout` | His SHOUT power (replaces the built-in shout sound once it has takes) | 100% | "TAKE THAT!" · "CAN'T STOP!" · "LET'S GO!" (the shout text the game already shows) |
| `Vault` | Effort vaulting a fence or climbing through | 35% | short efforts |

### Guests (`Voice/Guests/Default/<Line>`, or a character's own folder)

| Folder | When | Odds | Starter lines |
|---|---|---|---|
| `Hurt` | Hit and still standing (cuts in) | 100% | pain: "Agh!" · "Ow!" · sharp cries |
| `Death` | Out of the game (nothing cuts it off) | 100% | death screams, "No—!" |
| `Downed` | 360 Deal: knocked to the floor | 100% | "I'm down! Help!" · "Somebody help me!" |
| `Trip` | Slipped on baby oil or a trap, knocked flat | 100% | "Whoa—!" · "Ugh, the oil!" · a yelp and a thud of breath |
| `Stumble` | Staggered by a fresh coat of oil | 50% | "Whoa!" · "Ugh, slippery!" |
| `Thrown` | Launched through the air (his rush, a hangout slap) | 100% | a falling scream |
| `Scared` | He just spotted them, or stepped into view close by | 55% | "He's here!" · "Oh no, oh no…" · "Run!" · a gasp |
| `GotAway` | Broke off a chase | 40% | "Lost him…" · "That was close." · panting |
| `Carried` | Over his shoulder (straight away, then every 4–6.5 s) | 80% | "Put me down!" · "Let go of me!" · "Somebody help!" |
| `HitDiddy` | Just stunned Diddy | 45% | "Back off!" · "Not today!" · "Get away from me!" |
| `Thanks` | Helped up, or freed from the deal table | 70% | "Thanks!" · "I owe you one." · "Let's go, let's go!" |
| `Escaped` | Out through the exit gate | 100% | "I'm out!" · "We made it!" |
| `Swing` | Effort swinging a bat or spatula | 45% | short efforts ("Hyah!") |
| `Vault` | Effort vaulting or climbing through | 30% | short efforts |
| `Stunned` | Stunned by a flash, a train or a barricade | 100% | "Agh, my eyes!" · "Ugh!" |

A hidden guest never makes a sound, because a gasp would give the hiding spot away.

## For code

- `Audio/VoiceLineRules.cs`: the line list, odds, cooldowns, priorities, ranges and folder search order. This is pure
  code, tested in `Tools/HeadlessTests/Tests/VoiceLineRulesTests.cs`, which also checks every folder here is a real line.
- `Audio/VoiceBank.cs` loads and sorts the takes. `Audio/CharacterVoice.cs` is the 3D voice that follows a head.
- `Player/NetworkPlayerCharacter.VoiceLines.cs` holds `SayServer(line)`, the RPC (protocol 17), the timed lines (Prowl,
  Carried) and the chase start and end. The hooks are one `SayServer` call where each thing happens.
- Adding a line: add it to the enum with a new number, give it a spec, add a `SayServer` call, make its folder.
- The play test `ControllerMenuPlayTests.CharacterVoicesSpeakAfterWhatHappensInARealMatch` runs a real match with
  stand-in takes.
