import { fileURLToPath } from 'node:url';
import { defineConfig } from 'wxt';

const version = process.env.VEYLO_VERSION || '0.0.0';
// The package for the Chrome Web Store and Microsoft Edge Add-ons: `pnpm zip:store`. Told by the name of the script,
// because a build mode of its own would bring the development build of Solid.
const store = process.env.npm_lifecycle_event === 'zip:store';

// One source, two targets: Chrome, Edge and other Chromium browsers (MV3 service worker), and Firefox (MV3 event
// page). The version is the release tag's, passed in as VEYLO_VERSION; without it, 0.0.0 marks a local build.
// Locales: `locales/*.json` → `_locales/*/messages.json` via `@wxt-dev/i18n` (browser language; en first).
export default defineConfig({
  modules: ['@wxt-dev/module-solid', '@wxt-dev/i18n/module'],
  manifestVersion: 3,
  outDirTemplate: `{{browser}}-mv{{manifestVersion}}{{modeSuffix}}${store ? '-store' : ''}`,
  zip: {
    artifactTemplate: `veylo-extension-${version}-${store ? 'store' : '{{browser}}'}{{modeSuffix}}.zip`,
    sourcesTemplate: `veylo-extension-${version}-sources{{modeSuffix}}.zip`,
  },
  hooks: {
    // The archives are given out on their own, so they carry the license texts.
    'build:publicAssets': (_, files) => {
      for (const name of ['LICENSE', 'THIRD_PARTY_NOTICES.md']) {
        files.push({ absoluteSrc: fileURLToPath(new URL(`../${name}`, import.meta.url)), relativeDest: name });
      }
    },
  },
  manifest: ({ browser }) => ({
    // Browsers accept only numbers as the version. WXT takes them from the name: 1.2.3-beta.1 becomes 1.2.3.
    version_name: version,
    default_locale: 'en',
    name: '__MSG_extName__',
    description: '__MSG_extDescription__',
    icons: { 16: 'icon-16.png', 32: 'icon-32.png', 48: 'icon-48.png', 96: 'icon-96.png', 128: 'icon-128.png' },
    permissions: ['nativeMessaging', 'contextMenus', 'storage'],
    commands: {
      'fill-login': {
        suggested_key: { default: 'Ctrl+Shift+L', mac: 'Command+Shift+L' },
        description: '__MSG_cmdFillLogin__',
      },
    },
    // Chromium: a public key, so that an unpacked build always has the same extension ID
    // (dadkddpagjdhamdmfgcibobbkgeijfaa) and the host manifest can name it. The private key is not part of the repository.
    // A store gives the extension an ID of its own, so its package goes without.
    ...(browser !== 'firefox' && !store && {
      key: 'MIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEA17Vtk4tG3Btwc2bTGr+Z6mJRSj2CCyYZrkI8h0xQW418r4LeP0n4a5fTU+ADJKMiLbVwUTK+wngLrgxTcY6u6XgSDVfEnqzTA4/4fYQhT9VoX/t6ZhRqK4Y5VCt5fpT88ik2EVoQDPq016ABVxd8Lg2ggFfholA9zhYQixysHtrX2pfvR+g1fHbr9hrx9MEqol8rh1QDjnyHgsy9djlg7deH3yFOHdaPXmCV4MeOSjlBAmsvHrn3s6OkukreIMTOIDKyrIfhA9YseJcSXV8EjGXY0/SScgKg+bHelh9twiOswMOeOI5nn9fqHCFHNUW0hkRskdrDUBmFDVGsyIVmZwIDAQAB',
    }),
    ...(browser === 'firefox' && {
      browser_specific_settings: {
        gecko: {
          // Permanent once published on addons.mozilla.org, and the host manifest's allowed_extensions must match it.
          id: 'veylo@fablepeak.github.io',
          // data_collection_permissions only exists from Firefox 140; older versions would reject the manifest.
          strict_min_version: '140.0',
          // The extension itself collects nothing; page URLs only go to the app on this computer.
          data_collection_permissions: { required: ['none'] },
        },
      },
    }),
  }),
});
