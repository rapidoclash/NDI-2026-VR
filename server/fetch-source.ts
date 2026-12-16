// Fetches the text of a web page cited by the expert, to check its answer against it.
// The URL comes from a model, so it is untrusted: the server must never reach an internal address with it
// (loopback, private networks, link-local / cloud metadata, CGNAT, unique-local IPv6), directly, through DNS, or
// through a redirect. Every address a host resolves to must be public, and the connection goes to the address that
// was checked (no second DNS lookup an attacker could answer differently).

import { lookup } from 'node:dns/promises';
import http from 'node:http';
import https from 'node:https';
import { BlockList, isIP } from 'node:net';

export class SourceRefused extends Error {
  override name = 'SourceRefused';
}

/** Host name → addresses. */
export type Resolve = (host: string) => Promise<string[]>;
/** One HTTP GET of `url`, connected to `address` (already checked). Does not follow redirects. */
export type PinnedGet = (
  url: URL,
  address: string,
  signal: AbortSignal,
) => Promise<{ status: number; headers: Record<string, string>; body: AsyncIterable<Uint8Array> }>;

export type FetchSourceOptions = {
  resolve?: Resolve;
  get?: PinnedGet;
  maxBytes?: number;
  timeoutMs?: number;
  signal?: AbortSignal;
};

const MAX_REDIRECTS = 3;
const MAX_CHARS = 20_000;
const ALLOWED_PORTS = new Set(['', '80', '443']);
const TEXT_TYPES = /^(text\/(html|plain)|application\/xhtml\+xml)\b/i;

// Two lists: Node matches IPv4 addresses against IPv4-mapped IPv6 rules, which would block every IPv4 address.
const blockedV4 = new BlockList();
const blockedV6 = new BlockList();
for (const [net, prefix] of [
  ['0.0.0.0', 8],
  ['10.0.0.0', 8],
  ['100.64.0.0', 10],
  ['127.0.0.0', 8],
  ['169.254.0.0', 16],
  ['172.16.0.0', 12],
  ['192.0.0.0', 24],
  ['192.0.2.0', 24],
  ['192.168.0.0', 16],
  ['198.18.0.0', 15],
  ['198.51.100.0', 24],
  ['203.0.113.0', 24],
  ['224.0.0.0', 4],
  ['240.0.0.0', 4],
] as const)
  blockedV4.addSubnet(net, prefix, 'ipv4');
for (const [net, prefix] of [
  ['::', 128],
  ['::1', 128],
  ['::ffff:0:0', 96], // IPv4-mapped: refused whatever the IPv4 address
  ['64:ff9b::', 96], // NAT64
  ['100::', 64],
  ['2001:db8::', 32],
  ['fc00::', 7],
  ['fe80::', 10],
  ['ff00::', 8],
] as const)
  blockedV6.addSubnet(net, prefix, 'ipv6');

export function isPublicAddress(address: string): boolean {
  const family = isIP(address);
  if (family === 0) return false;
  return family === 4 ? !blockedV4.check(address, 'ipv4') : !blockedV6.check(address, 'ipv6');
}

const defaultResolve: Resolve = async (host) => (await lookup(host, { all: true, verbatim: true })).map((a) => a.address);

const defaultGet: PinnedGet = (url, address, signal) =>
  new Promise((resolve, reject) => {
    const family = isIP(address);
    const client = url.protocol === 'https:' ? https : http;
    const request = client.request(
      url,
      {
        method: 'GET',
        signal,
        headers: { 'User-Agent': 'MuseeGuide/0.1 (verification de sources)', Accept: 'text/html, text/plain;q=0.9' },
        // The connection goes to the checked address; TLS still checks the certificate of the host name.
        lookup: (_host, options, callback) => {
          if ((options as { all?: boolean }).all) (callback as (e: null, a: { address: string; family: number }[]) => void)(null, [{ address, family }]);
          else (callback as (e: null, a: string, f: number) => void)(null, address, family);
        },
      },
      (response) => {
        const headers: Record<string, string> = {};
        for (const [name, value] of Object.entries(response.headers)) if (value !== undefined) headers[name] = String(value);
        resolve({ status: response.statusCode ?? 0, headers, body: response });
      },
    );
    request.on('error', reject);
    request.end();
  });

function parse(raw: string): URL {
  let url: URL;
  try {
    url = new URL(raw);
  } catch {
    throw new SourceRefused('not a URL');
  }
  if (url.protocol !== 'http:' && url.protocol !== 'https:') throw new SourceRefused(`scheme ${url.protocol}`);
  if (url.username || url.password) throw new SourceRefused('credentials in the URL');
  if (!ALLOWED_PORTS.has(url.port)) throw new SourceRefused(`port ${url.port}`);
  return url;
}

/** The public address to connect to for `url`. Refuses when any address of the host is not public. */
async function publicAddress(url: URL, resolve: Resolve): Promise<string> {
  const host = url.hostname.replace(/^\[|\]$/g, '');
  let addresses: string[];
  if (isIP(host)) addresses = [host];
  else {
    try {
      addresses = await resolve(host);
    } catch {
      throw new SourceRefused(`cannot resolve ${host}`);
    }
  }
  if (addresses.length === 0) throw new SourceRefused(`no address for ${host}`);
  const internal = addresses.find((a) => !isPublicAddress(a));
  if (internal) throw new SourceRefused(`${host} resolves to a non-public address`);
  return addresses[0]!;
}

function htmlToText(html: string): string {
  return html
    .replace(/<(script|style|noscript|template)\b[\s\S]*?<\/\1\s*>/gi, ' ')
    .replace(/<!--[\s\S]*?-->/g, ' ')
    .replace(/<[^>]+>/g, ' ')
    .replace(/&nbsp;/g, ' ')
    .replace(/&amp;/g, '&')
    .replace(/&lt;/g, '<')
    .replace(/&gt;/g, '>')
    .replace(/&quot;/g, '"')
    .replace(/&#39;|&apos;/g, "'");
}

export async function fetchSourceText(raw: string, options: FetchSourceOptions = {}): Promise<string> {
  const { resolve = defaultResolve, get = defaultGet, maxBytes = 500_000, timeoutMs = 10_000 } = options;
  const signal = AbortSignal.any([options.signal ?? new AbortController().signal, AbortSignal.timeout(timeoutMs)]);
  signal.throwIfAborted();

  let url = parse(raw);
  for (let redirects = 0; ; redirects++) {
    const address = await publicAddress(url, resolve);
    signal.throwIfAborted();
    const response = await get(url, address, signal);

    if (response.status >= 300 && response.status < 400 && response.headers.location) {
      if (redirects >= MAX_REDIRECTS) throw new SourceRefused('too many redirects');
      url = parse(new URL(response.headers.location, url).href);
      continue;
    }
    if (response.status < 200 || response.status >= 300) throw new SourceRefused(`HTTP ${response.status}`);
    const type = response.headers['content-type'] ?? '';
    if (!TEXT_TYPES.test(type)) throw new SourceRefused(`content type ${type || 'missing'}`);

    const chunks: Uint8Array[] = [];
    let size = 0;
    for await (const chunk of response.body) {
      const room = maxBytes - size;
      chunks.push(chunk.length > room ? chunk.subarray(0, room) : chunk);
      size += Math.min(chunk.length, room);
      if (size >= maxBytes) break;
    }
    const text = Buffer.concat(chunks).toString('utf8');
    const plain = /html/i.test(type) ? htmlToText(text) : text;
    return plain.replace(/\s+/g, ' ').trim().slice(0, MAX_CHARS);
  }
}
