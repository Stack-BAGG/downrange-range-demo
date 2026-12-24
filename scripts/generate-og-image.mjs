#!/usr/bin/env node
/**
 * Regenerates web-overlay/og-range.png and public/og-range.png (1200x630)
 * from scripts/og-range.svg using sharp.
 *
 * Usage:
 *   node scripts/generate-og-image.mjs
 *   SHARP_MODULE_PATH=/path/to/sharp node scripts/generate-og-image.mjs
 */
import fs from "node:fs";
import path from "node:path";
import { createRequire } from "node:module";
import { fileURLToPath } from "node:url";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const rootDir = path.resolve(__dirname, "..");
const svgPath = path.join(__dirname, "og-range.svg");
const outOverlay = path.join(rootDir, "web-overlay", "og-range.png");
const outPublic = path.join(rootDir, "public", "og-range.png");

function loadSharp() {
  const candidates = [
    process.env.SHARP_MODULE_PATH,
    path.join(rootDir, "package.json"),
    path.resolve(rootDir, "..", "stackbagg-site", "package.json"),
  ].filter(Boolean);

  for (const candidate of candidates) {
    try {
      const req = candidate.endsWith("package.json")
        ? createRequire(candidate)
        : createRequire(import.meta.url);
      return candidate.endsWith("package.json") ? req("sharp") : req(candidate);
    } catch {
      // try next candidate
    }
  }
  throw new Error(
    "Could not locate 'sharp'. Install sharp or set SHARP_MODULE_PATH=/path/to/sharp."
  );
}

const sharp = loadSharp();
const svg = fs.readFileSync(svgPath);
const pngBuf = await sharp(svg)
  .resize(1200, 630, { fit: "fill" })
  .png({ compressionLevel: 9 })
  .toBuffer();

const meta = await sharp(pngBuf).metadata();
if (meta.width !== 1200 || meta.height !== 630) {
  throw new Error(`Expected 1200x630 PNG, got ${meta.width}x${meta.height}`);
}

fs.writeFileSync(outOverlay, pngBuf);
fs.writeFileSync(outPublic, pngBuf);
console.log(
  `Generated og-range.png (${meta.width}x${meta.height}, ${pngBuf.length} bytes) -> web-overlay/ & public/`
);
