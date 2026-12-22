# downrange-range-demo

Interactive 3D browser ballistics range deployed to **[range.stackbagg.com](https://range.stackbagg.com)**, powered by the open-source StackBAGG Down Range simulation suite:

- **[`Stack-BAGG/downrange-ballistics-core`](https://github.com/Stack-BAGG/downrange-ballistics-core)** — C++17 3D RK4 solver + C11 ABI + composable JSON catalog
- **[`Stack-BAGG/downrange-ballistics-unity`](https://github.com/Stack-BAGG/downrange-ballistics-unity)** — Unity UPM package (`com.stackbagg.downrange`) verified against all 39 golden trajectory vectors

> **Education & firearm safety simulation only.** This demo models nominal catalog physics (`provenance: nominal_estimate`) for interactive physics education and game-engine demonstration. It is **not** a real-world aiming, doping, or fire-control tool.

## Features

- **All 13 StackBAGG Down Range starter loads** (9mm, .45 ACP, .357 Mag, .38 Spl, .22 LR, .223 Rem, .308 Win, 6.5 Creedmoor, 7.62×39, 12 ga 00 Buck, 12 ga 1 oz Slug, 12 ga #7.5 Birdshot) paired with representative firearms.
- **25, 100, 300, and 500 yd AR500 steel targets** + dirt backstop berm, yardage lane markers, animated wind flag, hit flashes, and impact markers.
- **1-click Zero Presets (`25 / 100 / 300 / 500 yd`)** solved live against the RK4 integrator, plus a **33° High-Angle Safety Arc** preset.
- **4 Camera Views** (`Bench`, `Side Arc`, `Target`, `Follow Shot`) + **Slow-Motion (`0.15×`)** + **5-Shot Group** MOA dispersion demo.
- **Supersonic → Subsonic trails** (gold above Mach 1, ice-blue below Mach 1), **Sea Level vs Denver (5,000 ft, 86°F)** air density toggle, **0–25 mph Crosswind**, and **Suppressor / Muzzle Brake** modifiers.

## Repository Layout

- `unity/` — Unity `6000.7.1f1` source project referencing `com.stackbagg.downrange` via Git URL.
- `web-overlay/` — Custom StackBAGG dark-theme static shell (`index.html`, `app.js`, `styles.css`, `404.html`, `_headers`) with zero inline scripts for strict CSP.
- `public/` — Built static WebGL bundle deployed directly by Cloudflare Workers Static Assets (`wrangler.jsonc`).
- `scripts/build-webgl.sh` — Reproducible headless Unity CLI build script that compiles `unity/` into `public/`.

## Rebuilding Locally

Requires **Unity `6000.7.1f1`** with the **WebGL Build Support** module installed:

```bash
./scripts/build-webgl.sh
```

To preview locally:

```bash
python3 -m http.server 8765 --bind 127.0.0.1 -d public
# Open http://127.0.0.1:8765/
```

## Deploying to Cloudflare (`range.stackbagg.com`)

Mirrors `stackbagg-site`'s **Cloudflare Workers Static Assets** setup (`wrangler.jsonc` deploys `./public` with zero build step and applies `public/_headers`):

| Setting | Value |
| :--- | :--- |
| Repository | `Stack-BAGG/downrange-range-demo` |
| Production branch | `main` |
| Build command | *(none)* |
| Deploy command | `npx wrangler deploy` |
| Preview deploy command | `npx wrangler preview` |
| Custom domain | `range.stackbagg.com` |

## License

MIT — see [LICENSE](LICENSE).
