'use strict';
// Just enough of PNG to compare Playwright's screenshots (8 bit RGB or RGBA, not interlaced).

const zlib = require('node:zlib');

function decode(buffer) {
  let at = 8;
  let width = 0;
  let height = 0;
  let channels = 4;
  const data = [];
  while (at < buffer.length) {
    const length = buffer.readUInt32BE(at);
    const type = buffer.toString('ascii', at + 4, at + 8);
    const chunk = buffer.subarray(at + 8, at + 8 + length);
    if (type === 'IHDR') {
      width = chunk.readUInt32BE(0);
      height = chunk.readUInt32BE(4);
      if (chunk[8] !== 8 || ![2, 6].includes(chunk[9]) || chunk[12] !== 0) throw new Error('unexpected PNG format');
      channels = chunk[9] === 2 ? 3 : 4;
    } else if (type === 'IDAT') data.push(chunk);
    at += 12 + length;
  }

  const raw = zlib.inflateSync(Buffer.concat(data));
  const stride = width * channels;
  const pixels = Buffer.alloc(stride * height);
  const paeth = (a, b, c) => {
    const p = a + b - c;
    const pa = Math.abs(p - a);
    const pb = Math.abs(p - b);
    const pc = Math.abs(p - c);
    return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
  };
  for (let y = 0; y < height; y++) {
    const filter = raw[y * (stride + 1)];
    const line = raw.subarray(y * (stride + 1) + 1, (y + 1) * (stride + 1));
    for (let x = 0; x < stride; x++) {
      const at2 = y * stride + x;
      const left = x >= channels ? pixels[at2 - channels] : 0;
      const up = y > 0 ? pixels[at2 - stride] : 0;
      const upLeft = x >= channels && y > 0 ? pixels[at2 - stride - channels] : 0;
      const add = [0, left, up, (left + up) >> 1, paeth(left, up, upLeft)][filter];
      pixels[at2] = (line[x] + add) & 255;
    }
  }
  return { width, height, channels, pixels };
}

/** Share of pixels in a rectangle that differ between two screenshots of the same size. */
function difference(a, b, rect) {
  const [x0, y0, x1, y1] = rect ?? [0, 0, a.width, a.height];
  let differing = 0;
  for (let y = y0; y < y1; y++) {
    for (let x = x0; x < x1; x++) {
      const i = (y * a.width + x) * a.channels;
      const j = (y * b.width + x) * b.channels;
      if (Math.abs(a.pixels[i] - b.pixels[j]) + Math.abs(a.pixels[i + 1] - b.pixels[j + 1]) + Math.abs(a.pixels[i + 2] - b.pixels[j + 2]) > 30) differing++;
    }
  }
  return differing / ((x1 - x0) * (y1 - y0));
}

/** How much of a rectangle is not its most common colour, and how many colours it holds. */
function variety(image, rect) {
  const [x0, y0, x1, y1] = rect;
  const counts = new Map();
  for (let y = y0; y < y1; y++) {
    for (let x = x0; x < x1; x++) {
      const i = (y * image.width + x) * image.channels;
      const key = (image.pixels[i] >> 3) * 1024 + (image.pixels[i + 1] >> 3) * 32 + (image.pixels[i + 2] >> 3);
      counts.set(key, (counts.get(key) ?? 0) + 1);
    }
  }
  const top = Math.max(...counts.values());
  return { colours: counts.size, notDominant: 1 - top / ((x1 - x0) * (y1 - y0)) };
}

module.exports = { decode, difference, variety };
