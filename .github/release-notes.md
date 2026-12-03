## [12.0.0](https://github.com/Pronwan/rustplus-desktop/releases/tag/v12.0.0) (2026-12-03)

### ✨ Highlights

- **3D Lite for every camera**: instead of LiDAR points, the camera window rebuilds what a camera sees as a 3D world from its rays and the server's parsed map: the game's trees, terrain and roads, base walls, floors and roofs, animated players with names, and animals. Free, with daylight by the game's hour; the map parse is offered from the camera window.
- **HD cameras**: cameras with Facepunch's HD Premium show the full HD world (every model, animated players with what they hold, grass, water, decor, lights and shadows), with smoother model loading and a camera switcher.
- **Cameras on the 3D map**: every camera at its real position with its view cone; fly drones and steer PTZ cameras and turrets from a panel on the map, also in 3D Lite and without HD (Premium).
- **Live camera feed and base scanning (Premium)**: HD cameras draw bases, deployables, animals and players into the 3D map; scanned bases are saved to the Base Builder library as a Scanned build with an automatic picture.
- **The 3D map looks like Rust**: the game's ground textures, sea and rivers, and roads, trails and rails from Facepunch's meshes.
- **A fresh look**: design tokens, Fluent icons and motion across the app; Community Hub and Tickets redesigned for the sidebar.

### 🚀 Features & Enhancements

- **map**: fly drones from the 3D map, 3D Lite in the camera panel ([4e2fc23](https://github.com/Pronwan/rustplus-desktop/commit/4e2fc23cb2141b80b1490d690f3d0092ae74a7bc)) (Pronwan)
- **map**: cameras on the 3D map, camera feed and live view in place ([f639573](https://github.com/Pronwan/rustplus-desktop/commit/f6395734343b09ea4251dfb0bf6994bec5248e2f)) (Pronwan)
- **camera**: camera list for the camera window's switcher ([e2c617d](https://github.com/Pronwan/rustplus-desktop/commit/e2c617dd42b7e3c018f591000cb9db925acb50a8)) (Pronwan)
- **map**: offer the map parse from a camera window too ([0a10c34](https://github.com/Pronwan/rustplus-desktop/commit/0a10c349e243b4ec606920a63515b00d150618e5)) (Pronwan)
- **camera**: load the HD camera views from a private module ([7804b3d](https://github.com/Pronwan/rustplus-desktop/commit/7804b3d3a0c6f9f4164fa8d7db9e81a45c7d9536)) (Pronwan)
- **ui**: polish remaining overlays and add isolated Dev Sandbox tools ([7255bac](https://github.com/Pronwan/rustplus-desktop/commit/7255bac3fa3fd4df4b203473896fff4b18484bb6)) (JawadYzbk)
- **i18n**: add strings for tickets, community tabs and friends ([a1752b3](https://github.com/Pronwan/rustplus-desktop/commit/a1752b32915026b9d28fac89eb226bd1914a48e0)) (JawadYzbk)
- **ui**: add shared design tokens and Fluent motion helpers ([8953f00](https://github.com/Pronwan/rustplus-desktop/commit/8953f006bd4c3d21a5f7d5d074d5bc614ed9585a)) (JawadYzbk)

### 🐛 Bug Fixes & Stability

- **connection**: keep retrying a server that is restarting ([3ea9e89](https://github.com/Pronwan/rustplus-desktop/commit/3ea9e8938a88596e7e6d0fd35f3936b2a5d1cd54)) (Pronwan)
- **auth**: prompt to sign in again when the platform session expires ([5c3f98b](https://github.com/Pronwan/rustplus-desktop/commit/5c3f98b0e1f2985ca89502aa313a8703e4edc887)) (JawadYzbk)
- **chat**: keep drafts per channel and finish sends where they started ([f12846e](https://github.com/Pronwan/rustplus-desktop/commit/f12846ec430aabe2b890f0f5b3f4f00b2feaedbd)) (JawadYzbk)
- **chat**: clear the chat search when the chat closes ([d0af291](https://github.com/Pronwan/rustplus-desktop/commit/d0af2912a31d35b28539fb4acc94f398a8669415)) (JawadYzbk)
- **genetics**: show a retry when Genetics Lab cannot load ([9df0d0b](https://github.com/Pronwan/rustplus-desktop/commit/9df0d0b93f333c3aeb78b4e0f1c70320e1cadb90)) (JawadYzbk)
- **settings**: only offer settings the user can reach in search ([90ab890](https://github.com/Pronwan/rustplus-desktop/commit/90ab890928ec953dc74bddefc74db5be22fed67c)) (JawadYzbk)
- **devices**: keep a group toggle going past unavailable switches ([e7b64d5](https://github.com/Pronwan/rustplus-desktop/commit/e7b64d53e9860f795c3277a8f434609dc41f020d)) (JawadYzbk)
- **raid**: keep the catalog and shopping list reachable in narrow windows ([9088495](https://github.com/Pronwan/rustplus-desktop/commit/90884959e10ebd16b1695d74f11a2217d1a49ae2)) (JawadYzbk)
- **servers**: keep server names hidden in the delete confirmation ([1246310](https://github.com/Pronwan/rustplus-desktop/commit/1246310ce2b47f8b9533070abc6b1b5cd60d705c)) (JawadYzbk)
- **players**: stop View Players opening the Cameras tab ([228bc10](https://github.com/Pronwan/rustplus-desktop/commit/228bc10d4c3955585bb5a8151bd7cd9544e55935)) (JawadYzbk)
- **cloud**: keep the cloud lease through reconnects and failed renewals ([b66e0cb](https://github.com/Pronwan/rustplus-desktop/commit/b66e0cb9e827be6b7416a37351116c2fd202edbc)) (JawadYzbk)
- **chat**: claim each command before answering so the cloud never answers it too ([5a1f1b1](https://github.com/Pronwan/rustplus-desktop/commit/5a1f1b1d2c53d48b11d118f0561ac18019074bbe)) (JawadYzbk)
- **auth**: survive Smart App Control blocking RustPlus.Auth.dll ([26bc81d](https://github.com/Pronwan/rustplus-desktop/commit/26bc81dfbe27cdc241ac213d394c36d25b28b741)) (JawadYzbk)
- **menus**: pace flyout entrance to the compositor ([6dcc489](https://github.com/Pronwan/rustplus-desktop/commit/6dcc489c03241e692dbf9cb301dfc943a17109b6)) (JawadYzbk)

### 👥 Contributors

Special thanks to: @JawadYzbk, @Pronwan

**Full Changelog**: https://github.com/Pronwan/rustplus-desktop/compare/v11.4.3...v12.0.0
