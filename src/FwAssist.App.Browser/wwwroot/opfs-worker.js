// Writes to the site's private storage (OPFS). A worker, because the only way to write a file
// there that every Safari with OPFS has is a sync access handle, and those exist in workers only.
const rootName = 'fwassist-data';

async function directory(parts, create) {
  let dir = await (await navigator.storage.getDirectory()).getDirectoryHandle(rootName, { create: true });
  for (const part of parts) dir = await dir.getDirectoryHandle(part, { create });
  return dir;
}

// The file being written, part by part. Only one at a time: main.js waits for each part.
let open = null;

function close() {
  open?.close();
  open = null;
}

async function write({ path, buffer, from, last }) {
  try {
    if (from === 0) {
      close();
      const parts = path.split('/');
      const name = parts.pop();
      const file = await (await directory(parts, true)).getFileHandle(name, { create: true });
      open = await file.createSyncAccessHandle();
      open.truncate(0);
    }

    const bytes = new Uint8Array(buffer);
    let at = 0;
    while (at < bytes.length) at += open.write(bytes.subarray(at), { at: from + at });
    if (last) open.flush();
  } catch (e) {
    close();
    throw e;
  }

  if (last) close();

  // What was written, for the list of stored files; checked when the file is read back.
  const digest = new Uint8Array(await crypto.subtle.digest('SHA-256', buffer));
  return [...digest].map(b => b.toString(16).padStart(2, '0')).join('');
}

async function remove(path) {
  // What is left open is a file whose copy was given up, and this is its removal.
  close();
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
    if (data.op === 'write') sha = await write(data);
    else if (data.op === 'remove') await remove(data.path);
    self.postMessage({ id: data.id, sha });
  } catch (e) {
    self.postMessage({ id: data.id, error: `${e.name}: ${e.message}` });
  }
};
