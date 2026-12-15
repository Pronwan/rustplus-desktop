// Closed test: do the Rust+ requests the app gives up on after 10 s get an answer if we wait longer?
//
// Opens one companion socket the way the app does (wss://companion-rust.facepunch.com/socket/{serverId}
// with the rustplus.auth.v1 subprotocol), sends each request kind once, a few seconds apart, then keeps
// the socket open and logs every reply with how long it took. Nothing times out on our side.
//
// Reads the app's own files: %APPDATA%\RustPlusDesk\profiles.json (server id, Steam id, player token) and
// rustplusjs-config.json (the Rust+ login). Prints no secrets. No npm packages: Node 22+ has WebSocket.
//
//   node tools/rustplus-wait-probe.mjs [server name part] [--wait 180] [--gap 3] [--v 1796442656035]

import { readFileSync } from "node:fs";
import { join } from "node:path";

const args = process.argv.slice(2);
const opt = (name, def) => { const i = args.indexOf(name); return i >= 0 ? args.splice(i, 2)[1] : def; };
const waitSec = Number(opt("--wait", "180"));
const gapSec = Number(opt("--gap", "3"));
const version = opt("--v", "1796442656035");
const nameFilter = (args[0] ?? "").toLowerCase();

const dir = join(process.env.APPDATA, "RustPlusDesk");
const read = (f) => JSON.parse(readFileSync(join(dir, f), "utf8").replace(/^﻿/, ""));
const profiles = read("profiles.json").filter((p) => p.ServerId && p.SteamId64 && p.PlayerToken);
const profile = profiles.find((p) => (p.Name ?? "").toLowerCase().includes(nameFilter)) ?? profiles[0];
const token = read("rustplusjs-config.json").rustplus_auth_token;
if (!profile || !token) { console.error("No paired server or no Rust+ login in the app's files."); process.exit(1); }

// ---- minimal protobuf -------------------------------------------------------------------------
const varint = (n) => {
  let v = BigInt.asUintN(64, BigInt(n));
  const out = [];
  do { let b = Number(v & 0x7fn); v >>= 7n; if (v) b |= 0x80; out.push(b); } while (v);
  return out;
};
const tag = (field, wire) => varint((field << 3) | wire);
const lenField = (field, bytes) => [...tag(field, 2), ...varint(bytes.length), ...bytes];

// AppRequest field numbers (RustPlusContracts.proto)
const KINDS = {
  getInfo: 8, getTime: 9, getTeamInfo: 11, getTeamChat: 12, getMapMarkers: 18, getClanInfo: 21, getClanChat: 23,
};
const RESPONSE_FIELDS = {
  4: "success", 5: "error", 6: "info", 7: "time", 8: "map", 9: "teamInfo", 10: "teamChat", 11: "entityInfo",
  12: "flag", 13: "mapMarkers", 15: "clanInfo", 16: "clanChat", 17: "nexusAuth", 20: "cameraInfo",
};
const BROADCAST_FIELDS = { 4: "teamChanged", 5: "teamMessage", 6: "entityChanged", 7: "clanChanged",
  8: "clanMessage", 10: "cameraRays" };

function request(seq, field) {
  return Uint8Array.from([
    ...tag(1, 0), ...varint(seq),
    ...tag(2, 0), ...varint(BigInt(profile.SteamId64)),
    ...tag(3, 0), ...varint(BigInt.asIntN(32, BigInt(profile.PlayerToken))),
    ...lenField(field, []),
  ]);
}

function fields(buf) {
  const out = [];
  let i = 0;
  const rv = () => { let r = 0n, s = 0n, b; do { b = buf[i++]; r |= BigInt(b & 0x7f) << s; s += 7n; } while (b & 0x80); return r; };
  while (i < buf.length) {
    const key = Number(rv()), field = key >> 3, wire = key & 7;
    if (wire === 0) out.push({ field, value: rv() });
    else if (wire === 2) { const len = Number(rv()); out.push({ field, bytes: buf.subarray(i, i + len) }); i += len; }
    else if (wire === 5) { out.push({ field, bytes: buf.subarray(i, i + 4) }); i += 4; }
    else if (wire === 1) { out.push({ field, bytes: buf.subarray(i, i + 8) }); i += 8; }
    else throw new Error("wire type " + wire);
  }
  return out;
}

// ---- run --------------------------------------------------------------------------------------
const b64url = Buffer.from(token, "utf8").toString("base64").replace(/=+$/, "").replace(/\+/g, "-").replace(/\//g, "_");
const url = `wss://companion-rust.facepunch.com/socket/${profile.ServerId.toLowerCase()}?v=${version}`;
const t0 = Date.now();
const ts = () => ((Date.now() - t0) / 1000).toFixed(1).padStart(6) + "s";
const pending = new Map();

console.log(`server: ${profile.Name}`);
console.log(`waiting up to ${waitSec}s after the last request; ${gapSec}s between requests; v=${version}`);

const ws = new WebSocket(url, ["rustplus.auth.v1", b64url]);
ws.binaryType = "arraybuffer";

ws.onopen = async () => {
  console.log(`${ts()} socket open (protocol ${ws.protocol || "none"})`);
  let seq = 1;
  for (const [name, field] of Object.entries(KINDS)) {
    pending.set(seq, { name, sentAt: Date.now() });
    ws.send(request(seq, field));
    console.log(`${ts()} -> #${seq} ${name}`);
    seq++;
    await new Promise((r) => setTimeout(r, gapSec * 1000));
  }
  setTimeout(finish, waitSec * 1000);
};

ws.onmessage = (ev) => {
  const top = fields(new Uint8Array(ev.data));
  for (const f of top) {
    if (f.field === 1) {
      const inner = fields(f.bytes);
      const seq = Number(inner.find((x) => x.field === 1)?.value ?? -1);
      const kinds = inner.filter((x) => x.field !== 1);
      const what = kinds.map((x) => {
        const n = RESPONSE_FIELDS[x.field] ?? `field${x.field}`;
        if (x.field === 5) return `error "${Buffer.from(fields(x.bytes).find((e) => e.field === 1)?.bytes ?? []).toString()}"`;
        return `${n} (${x.bytes?.length ?? 0} B)`;
      }).join(", ") || "empty";
      const p = pending.get(seq);
      const took = p ? ((Date.now() - p.sentAt) / 1000).toFixed(1) + "s" : "?";
      console.log(`${ts()} <- #${seq} ${p?.name ?? "?"}: ${what} after ${took}${p && Date.now() - p.sentAt > 10000 ? "  ** LATER THAN 10 s **" : ""}`);
      pending.delete(seq);
    } else if (f.field === 2) {
      const kind = fields(f.bytes).map((x) => BROADCAST_FIELDS[x.field] ?? `field${x.field}`).join(", ");
      console.log(`${ts()} <- broadcast: ${kind}`);
    }
  }
};

ws.onerror = (ev) => console.log(`${ts()} socket error: ${ev.message ?? ev.error?.message ?? "unknown"}`);
ws.onclose = (ev) => { console.log(`${ts()} socket closed: code ${ev.code} ${ev.reason || ""}`); finish(); };

let done = false;
function finish() {
  if (done) return;
  done = true;
  console.log("\nnever answered: " + ([...pending.values()].map((p) => p.name).join(", ") || "none"));
  try { ws.close(); } catch {}
  setTimeout(() => process.exit(0), 500);
}
