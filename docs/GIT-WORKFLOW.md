# Git and distribution workflow

## Repository roles

- `Diablo-Loc/Nexalyt`: public application source and this website. Public source was explicitly authorized by Nguyễn Đăk Lộc on 29 November 2026. Visibility does not change source licensing.
- `Diablo-Loc/Nexalyt-Releases`: public installers and stable update feed. Never push application history here.
- `main`: reviewed source. Feature work uses `feature/...` or `fix/...` branches and pull requests.
- `gh-pages`: website-only snapshot for free GitHub Pages hosting. No application code, logs or secrets on this branch.

The website is static HTML/CSS/JS in `website/`; no build system, hosted database, analytics or paid service. Publish a reviewed copy of that directory to `gh-pages`. GitHub Settings → Pages uses `gh-pages` / root. Source branch history and tags are not rewritten to publish the site.

## Daily work

```powershell
git switch main
git pull --ff-only
git switch -c fix/short-description
# make a focused change and verify it
git add <reviewed-files>
git diff --cached
git commit -m "fix: describe the resulting behavior"
git push -u origin HEAD
```

Open a PR into main. Keep CI read-only, require human review and do not put a token in a remote URL. Configure branch protection in GitHub when available; do not describe it as enabled until confirmed. Do not push `--all`, `--mirror` or `--force`. Existing Phase01–06 tags and the product v1.0.0 tag remain immutable.

## Website updates

Preview `website/` on localhost, check mobile/keyboard behavior, actual download links, version/checksum and privacy text. Publish only that directory, never the whole source checkout. The download button is deliberately pinned to a reviewed product version; update the version, bytes and SHA256 together for the next release. The secondary link always opens official latest releases.

The website has separate `index.html`/`en.html`, `guide.html`/`guide-en.html` and privacy pages, so languages work without JavaScript and can be linked directly. `website/media/` contains only the reviewed, sanitized app stills, tutorial MP4, chapter data and VI/EN WebVTT captions. No raw screenshots, logs, API keys or private process list may be published. The tutorial is an annotated still-image walkthrough, not a continuous recording or proof of completed system changes.

Optional media regeneration uses `scripts/render-tutorial.py` with a locally available FFmpeg and font; it never installs tools, is not an app/runtime dependency and refuses to overwrite existing output. Review all input images, claims, chapter targets and captions first. Keep the source-image/version provenance honest when the UI changes. The current video is142seconds and loads only on an explicit play action (`preload=none`), with native controls and full written guidance if video cannot load.

## Product release

Build the actual source commit using `scripts/package-release.ps1` with the reviewed capture/prerequisite inputs. Validate that exact installer, retain preferences/history, and publish only installer, SHA256SUMS.txt and release notes to Nexalyt-Releases. Use product tags such as v1.0.1, not phase tags. Download all public files back and compare hashes. Verify the real installed update lookup. No automatic release is granted by CI or a source push.

## Current published product

v1.0.0 payload comes from source4a5c408. Documentation/website changes after that commit do not modify the published installer. Use `git show v1.0.0` to inspect the exact local source tag; the separate distribution repository's product tag belongs to its distribution-only history.
