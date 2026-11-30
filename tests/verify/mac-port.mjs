// Which Appium endpoint the real-app scripts talk to (owner brief of 30 Nov 2026: another project's run may use the
// Mac at the same time, so this run uses an Appium port of its own, checked free first). The port comes from
// tests/verify/testsettings.json (Verify.Mac.AppiumPort), never from an environment variable; 4723 when unset.
import { existsSync, readFileSync } from 'node:fs';
import { testSettings } from '../../.tfcore/utils/tf-testsettings.mjs';

export function appiumPort() {
  const port = Number(testSettings()?.Verify?.Mac?.AppiumPort);
  return Number.isInteger(port) && port > 1024 && port < 65536 ? port : 4723;
}

export function bootFile() {
  return `tests/.artifacts/verify/boot-${appiumPort()}.json`;
}

export function boot() {
  const file = bootFile();
  const data = existsSync(file) ? JSON.parse(readFileSync(file, 'utf8')) : {};
  return { url: data.url || `http://localhost:${appiumPort()}`, bundle_id: data.bundle_id || 'com.techierathore.trstudio', app_path: data.app_path || '/Applications/TrStudio.app', ...data };
}
