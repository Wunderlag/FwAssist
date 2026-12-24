// Writes to the site's private storage (OPFS). A worker, because the only way to write a file
// there that every Safari with OPFS has is a sync access handle, and those exist in workers only.
const rootName = 'fwassist-data';

async function directory(parts, create) {
  let dir = await (await navigator.storage.getDirectory()).getDirectoryHandle(rootName, { create: true });
  for (const part of parts) dir = await dir.getDirectoryHandle(part, { create });
  return dir;
}

async function write(path, buffer) {
  const parts = path.split('/');
  const name = parts.pop();
  const file = await (await directory(parts, true)).getFileHandle(name, { create: true });
  const handle = await file.createSyncAccessHandle();
  try {
    handle.truncate(0);
    const bytes = new Uint8Array(buffer);
    let at = 0;
    while (at < bytes.length) at += handle.write(bytes.subarray(at), { at });
    handle.flush();
  } finally {
    handle.close();
  }

  // What was written, for the list of stored files; checked when the file is read back.
  const digest = new Uint8Array(await crypto.subtle.digest('SHA-256', buffer));
  return [...digest].map(b => b.toString(16).padStart(2, '0')).join('');
}

async function remove(path) {
  const parts = path.split('/');
  const name = parts.pop();
  try {
    await (await directory(parts, false)).removeEntry(name, { recursive: true });
  } catch (e) {
    if (e.name !== 'NotFoundError') throw e;
  }
}

self.onmessage = async ({ data }) => {
  try {
    let sha;
    if (data.op === 'write') sha = await write(data.path, data.buffer);
    else if (data.op === 'remove') await remove(data.path);
    self.postMessage({ id: data.id, sha });
  } catch (e) {
    self.postMessage({ id: data.id, error: `${e.name}: ${e.message}` });
  }
};
