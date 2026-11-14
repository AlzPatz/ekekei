# P0 reference harness

This harness made `reference/p0/` (ticket P0b). It drives the original game in `legacy/altplayground.xyz` in headless Firefox through puppeteer-core, using a virtual 60 Hz clock and the scripted input in `routes.json`.

    node tools/p0-harness/harness.js --site legacy/altplayground.xyz --out <dir> [--variants a,b,c,c-nonoise]

- It needs Node 22, Firefox (`FIREFOX`, default `/usr/bin/firefox`) and a puppeteer-core module (`PUPPETEER_CORE`; 25.16 was used). No node_modules are kept in the repo.
- It serves the site itself on a free localhost port and stops the server on exit.
- See `reference/p0/README.md` for the conventions and the measured values.
- `<dir>/frames/b` becomes `reference/p0/frames-b`, and `<dir>/frames/c-nonoise` becomes `reference/p0/frames-c`. The full frame and target set lives in the desk asset asset-ekekei-p0-reference.
