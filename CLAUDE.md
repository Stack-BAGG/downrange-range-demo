# CLAUDE.md — downrange-range-demo

## Mission
Open-source (MIT) Unity 6 WebGL 3D shooting range sandbox deployed to `range.stackbagg.com` via Cloudflare Workers Static Assets (`wrangler.jsonc` → `./public`).

## Key Rules
- Educational physics & firearm safety framing only — never add fire-control, reticle holdover, or real-world aiming claims.
- Keep `unity/Packages/manifest.json` pinned to the public GitHub UPM URL (`https://github.com/Stack-BAGG/downrange-ballistics-unity.git`), never local `file:` paths.
- Keep `web-overlay/index.html` free of inline `<script>` and `<style>` blocks so strict CSP in `web-overlay/_headers` stays intact.
- Keep every file inside `public/` under Cloudflare Workers Static Assets' 25 MiB per-file limit (`Gzip` + `decompressionFallback = true` keeps the entire build around ~6.5 MB).
- Always rebuild `public/` via `./scripts/build-webgl.sh` so `web-overlay/` files (`_headers`, `404.html`, `index.html`, `app.js`, `styles.css`) stay synchronized with `public/Build/`.
