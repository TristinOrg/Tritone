"use strict";

const assert = require("node:assert/strict");
const { spawn } = require("node:child_process");
const { once } = require("node:events");
const fs = require("node:fs/promises");
const net = require("node:net");
const os = require("node:os");
const path = require("node:path");
const { createInterface } = require("node:readline");
const { test } = require("node:test");

const sample = path.resolve(__dirname, "../Samples~/AfterHours");

async function startService(t, file, variables) {
  const child = spawn(process.execPath, [path.join(sample, "LocalServices", file)], {
    env: { ...process.env, ...variables },
    stdio: ["ignore", "pipe", "inherit"],
    windowsHide: true,
  });
  t.after(async () => {
    if (child.exitCode !== null || child.signalCode !== null) return;
    const done = once(child, "exit");
    child.kill();
    await done;
  });
  const lines = createInterface({ input: child.stdout });
  for await (const line of lines) {
    const match = line.match(/listening on .*:(\d+)/);
    if (match) return Number(match[1]);
  }
  throw new Error(file + " exited before announcing a port");
}

test("content host streams the manifest, injects one failure and stays available", { timeout: 10000 }, async (t) => {
  const root = await fs.mkdtemp(path.join(os.tmpdir(), "TritoneHost-"));
  t.after(() => fs.rm(root, { recursive: true, force: true }));
  const bytes = Buffer.alloc(512 * 1024, 42);
  await fs.writeFile(path.join(root, "manifest.json"), "{}");
  await fs.writeFile(path.join(root, "sample.bundle"), bytes);
  const port = await startService(t, "content-host.js", {
    AFTER_HOURS_CONTENT_PORT: "0",
    AFTER_HOURS_CONTENT_ROOT: root,
    AFTER_HOURS_CORRUPT_FIRST_BUNDLE: "1",
  });
  const url = "http://127.0.0.1:" + port + "/";
  assert.equal((await fetch(url + "missing")).status, 404);
  assert.equal((await fetch(url + "%00")).status, 400);
  assert.equal(await (await fetch(url + "manifest.json")).text(), "{}");
  const download = async () => Buffer.from(await (await fetch(url + "sample.bundle")).arrayBuffer());
  const first = await download();
  first[0] ^= 0xff;
  assert.ok(first.equals(bytes));
  assert.ok((await download()).equals(bytes));
});

function int(value) {
  const bytes = Buffer.alloc(4);
  bytes.writeInt32LE(value);
  return bytes;
}

function frame(...parts) {
  const payload = Buffer.concat(parts);
  return Buffer.concat([int(payload.length), payload]);
}

test("relay accepts split frames and consecutive messages from the generated protocol", { timeout: 10000 }, async (t) => {
  const port = await startService(t, "relay.js", { AFTER_HOURS_RELAY_PORT: "0" });
  const source = await fs.readFile(path.join(sample, "Runtime/Generated/Network/NetworkMessages.Generated.cs"), "utf8");
  const [, id, major, minor, minimum, hash] = source.match(
    /new NetworkProtocolDescriptor\("([^"]+)", (\d+), (\d+), (\d+), "([0-9a-f]+)"\)/);
  const hello = frame(int(0x31545254), int(1), frame(Buffer.from(id)),
    int(+major), int(+minor), int(+minimum), frame(Buffer.from(hash)));
  const socket = net.createConnection(port, "127.0.0.1");
  t.after(() => socket.destroy());
  await once(socket, "connect");
  const ping = frame(int(201), int(12345));
  const report = frame(int(200), frame(Buffer.from("last-stop")), frame(Buffer.alloc(256 * 1024, 65)));
  socket.write(hello.subarray(0, 2));
  socket.write(Buffer.concat([hello.subarray(2), ping, report.subarray(0, 100)]));
  socket.end(report.subarray(100));

  const chunks = [];
  for await (const chunk of socket) chunks.push(chunk);
  const reply = Buffer.concat(chunks);
  assert.equal(reply.readInt32LE(4), 0x31545254);
  assert.equal(reply.readInt32LE(8), 2);
  assert.equal(reply.readInt32LE(12), 1);
  const messages = reply.subarray(4 + reply.readInt32LE(0));
  assert.deepEqual(messages, Buffer.concat([
    frame(int(202), int(12345)),
    frame(int(200), frame(Buffer.from("last-stop")), frame(Buffer.from("RELAY_ACK"))),
  ]));
});
