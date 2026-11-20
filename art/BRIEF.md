# Art brief: desk-buddy

For whoever draws her (an image model driven by Codex, or a person). Only images:
do not change code. Put every file in `art/raw/` under the exact names below, and log
each prompt you used in `art/PROMPTS.md` (file name, model, prompt, seed if any).

## Working alongside Claude

Claude Code works in this same folder at the same time (the app in `app/`, the mod in
`hooks/`). To stay out of each other's way:

- **Codex writes only under `art/`** (`art/raw/`, `art/PROMPTS.md`, `art/STATUS.md`);
  it never edits, moves, formats or deletes anything else, and runs no build.
- **Claude never writes under `art/raw/`**; it reads the images and cuts them into
  layers elsewhere (`app/DeskBuddy/Assets/`).
- Git: Codex may commit, but only its own paths (`git add art/` — never `git add -A`
  or `git commit -a`), with a message starting `art:`. Never rebase, reset, stash or
  push. Claude does the same with its own paths.
- **`art/STATUS.md`** is the handover: Codex lists each file it finished (name, one
  line on what it shows, anything off about it) and what it is drawing next. Claude
  reads it, and writes its notes back under a `## From Claude` heading at the end (a
  pose that needs redoing, a variant that moved too much). Each side edits only its
  own part.

## Who she is

An original character made for this project: a small desk companion who sits on the
desktop and keeps the person company while an AI writes code. Cheerful, a little
sleepy, proud when things work.

- Cute **half-anime illustration**, not pixel art: clean dark-brown line art of even
  weight, soft two-tone cel shading, a light rim highlight, gentle colors. Readable at
  small size (she is shown at 120-200 px tall), so bold shapes, a big head
  (chibi-ish, about 3 heads tall), large expressive eyes.
- Short fluffy **bob hair, saturated orange** (`#F28C28` family), one curly ahoge
  strand on top, and two small **cat ears** in the same orange with pale pink inner ear.
- Big **blue-violet eyes** with glints.
- An oversized **saturated green hoodie** (`#3FAE49` family), sleeves covering half her
  hands, a small **white/cream star** on the chest, hood down.
- Navy shorts, white sneakers with light gray soles, short white socks.
- Pale peach skin, light pink blush.
- Modest and wholesome: no suggestive poses or framing, a regular kid-friendly outfit.

### Color rules (the app recolors her per AI model)

The app turns the orange hair and the green hoodie into other colors for other skins
(teal, pink, purple, blue, black…). For that to work:

- Hair is the **only** orange thing; hoodie is the **only** green thing.
- Nothing else orange, yellow-orange or green: the star is white/cream, eyes are
  blue-violet, props are white, gray, brown, blue or pink.
- Shade the hair with deeper orange-reds and light yellow-orange highlights; shade the
  hoodie with deeper greens (a slight blue-green lean in shadows is fine).

### Do not

Copy any existing character, mascot, outfit, logo or artist's specific style; put
text, model names or brand logos on her clothes; add a background scene.

## Canvas rules (important: the app layers these images)

- **512 × 512 PNG**, **transparent background**. If the model cannot make transparency,
  use a flat solid **#FF00FF** background with no gradient and no shadow on it.
- She faces the viewer (front or a slight 3/4 turn), **centered**, feet resting on
  y ≈ 488, top of the ears around y ≈ 40. **Same size and position in every image.**
- No ground shadow, no frame, no text, no watermark.
- **Variants of one pose must match pixel for pixel except what changes.** Make them by
  editing the base image (image edit / inpaint: "change only the eyes to closed"), not
  by generating anew. The app finds the changed region by comparing the two images and
  cuts it out as a layer, so an unchanged hair strand that moved breaks it.

## Files

Draw in this order. Show `ref_sheet.png` and `base_stand.png` to Arthur before going on.

### 1. Reference

| File | What |
| --- | --- |
| `ref_sheet.png` | (any canvas) a character sheet: front, 3/4, back, a few expressions. Only for keeping her the same; not used in the app. |

### 2. Standing (the main pose)

| File | What |
| --- | --- |
| `base_stand.png` | Standing relaxed, arms down, soft smile, eyes open. |
| `stand_blink.png` | Edit of base: eyes closed (gentle curved lines), nothing else changed. |
| `stand_half.png` | Edit of base: eyes half-lidded, sleepy. |
| `stand_happy.png` | Edit of base: happy closed eyes `^ ^`, open smile. |
| `stand_surprised.png` | Edit of base: eyes wide, small round mouth. |
| `stand_talk.png` | Edit of base: mouth open mid-word, eyes as base. |
| `stand_wave.png` | Edit of base: her right arm (viewer's left) raised high, waving, cheerful face. Only the arm and face change. |
| `stand_cheer.png` | Both arms up, fists, happy closed eyes, open smile (a new image is fine). |
| `stand_oops.png` | Startled: shoulders up, hands raised near her face, wide eyes, wobbly mouth. |
| `stand_tea.png` | Holding a white mug with both hands at chest height, content face, tiny steam. |
| `stand_stretch.png` | Stretching, arms up and back, eyes closed, yawning mouth. |

### 3. Sitting (working)

Sitting cross-legged on the floor, same scale (she is lower in the frame, feet/bottom
on y ≈ 488).

| File | What |
| --- | --- |
| `sit_laptop.png` | A small white/gray laptop on her lap, hands on the keys, looking down at the screen, focused. |
| `sit_laptop_blink.png` | Edit: eyes closed. |
| `sit_laptop_type.png` | Edit: hands in a different typing position (only the hands change). |
| `sit_read.png` | Holding an open book (blue or brown cover), reading, eyes down. |
| `sit_read_turn.png` | Edit: one hand turning a page. |
| `sit_sleep.png` | Dozing off sitting, head tilted to one side, eyes closed, mouth a small `o`. |
| `sit_sleep_nod.png` | Edit: head tilted a bit further (a nod). |

### 4. Extras (separate small PNGs, transparent, any size up to 256 px)

`fx_sparkles.png` (a few cream/white sparkles), `fx_exclaim.png` (a red `!` in a little
burst), `fx_zzz.png` (three blue `z`), `fx_heart.png` (pink heart), `fx_sweat.png`
(a blue sweat drop), `fx_steam.png` (soft white steam curl).

## Check before handing over

- All 512 × 512, transparent (or flat #FF00FF), she is the same girl in every image,
  same scale, feet on the same line.
- Edits change only what their row says.
- Hair orange, hoodie green, nothing else in those colors.
- `art/PROMPTS.md` lists every file with its prompt.
