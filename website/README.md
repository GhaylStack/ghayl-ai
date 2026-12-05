# Ghayl AI public site scaffold

Self-contained static marketing and documentation files for a future **GhaylStack/ghayl-ai-site** repository and GitHub Pages project URL `/ghayl-ai-site/`. Relative assets and document links work under that project base without a routing server or an SPA fallback. The private application's backend, dashboard source, environment files, evaluation data and model artifacts are not part of this directory.

The scaffold uses local Tajawal fonts, the existing Ghayl AI mark, small CSS/JavaScript assets, Arabic/English, RTL/LTR, persistent light/dark mode, mobile navigation and reduced-motion support. It has no package installation, third-party runtime, analytics, tracking, remote font request or embedded external service.

## Preview

```bash
python3 -m http.server 8000 --directory website
```

Open `http://localhost:8000`. To verify the future project base, serve a parent directory that contains the site directory named `ghayl-ai-site`, then open `/ghayl-ai-site/`.

The generated HTML is checked in. To regenerate it after editing the bilingual page content:

```bash
python3 website/scripts/generate.py
```

## Publication gate

**Do not publish this scaffold before the application's acceptance gates pass and the final public content has been reviewed against the verified release.** No deployment workflow is included at this stage. `assets/release.json` explicitly records validation status and `publicationAllowed: false`; it is a release record, not a claim of an operational production release.

Before a separate public repository or Pages deployment is created:

1. Finish application build, migration, security, live-provider and real UI validation.
2. Replace the clearly labelled screenshot placeholders with approved real UI captures; review them for credentials, personal data and internal source text.
3. Replace provisional feature states and deployment caveats using the exact final validation report. Do not convert fixture size into a pass count or citation validity into factual accuracy.
4. Verify AR/EN, both themes, mobile layout, keyboard navigation, all internal links and the `/ghayl-ai-site/` base.
5. Export **only this directory's public site assets and documentation** into the public repository. Do not publish the private application repository or its history.

## Content ownership

`scripts/generate.py` contains the public page text. `assets/site.css` and `site.js` provide the shared presentation. Font licensing is in `assets/fonts/OFL.txt`. Application and model licenses are described by the model/deployment documents and remain distinct from public-site code. This initial scaffold intentionally provides no fabricated screenshots, customer logos, testimonials, production metrics or completion percentage.
