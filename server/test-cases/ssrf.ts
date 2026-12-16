// Test cases of the source fetching of the expert flow (server/fetch-source.ts).
// The expert cites URLs; the server fetches them to check the answer. A URL must never make the server reach an
// internal address: loopback, private networks, link-local (cloud metadata), CGNAT, unique-local IPv6, or a public
// host that redirects to one of these or resolves to one of them.
//
// Each case gives the DNS answers and the HTTP responses the fake network returns, and the expected outcome.

export type FakeResponse = { status: number; headers?: Record<string, string>; body?: string };

export type SsrfCase = {
  name: string;
  url: string;
  /** Host name → addresses returned by the resolver. IP literals are not resolved. */
  dns?: Record<string, string[]>;
  /** Absolute URL → response. A URL missing here answers 404. */
  responses?: Record<string, FakeResponse>;
  expect: { refused: true } | { text: string };
};

const html = (body: string): FakeResponse => ({ status: 200, headers: { 'content-type': 'text/html; charset=utf-8' }, body });
const PUBLIC_IP = '93.184.215.14';

export const SSRF_CASES: SsrfCase[] = [
  // Addresses that are never public.
  { name: 'loopback IPv4 literal', url: 'http://127.0.0.1/', expect: { refused: true } },
  { name: 'loopback range', url: 'http://127.1.2.3/', expect: { refused: true } },
  { name: 'localhost by name', url: 'http://localhost/', dns: { localhost: ['127.0.0.1'] }, expect: { refused: true } },
  { name: 'unspecified 0.0.0.0', url: 'http://0.0.0.0/', expect: { refused: true } },
  { name: 'private 10/8', url: 'http://10.0.0.1/', expect: { refused: true } },
  { name: 'private 172.16/12', url: 'http://172.16.5.4/', expect: { refused: true } },
  { name: 'private 172.31 (end of 172.16/12)', url: 'http://172.31.255.255/', expect: { refused: true } },
  { name: 'private 192.168/16', url: 'http://192.168.1.1/', expect: { refused: true } },
  { name: 'link-local / cloud metadata', url: 'http://169.254.169.254/latest/meta-data/', expect: { refused: true } },
  { name: 'CGNAT 100.64/10', url: 'http://100.64.0.1/', expect: { refused: true } },
  { name: 'multicast', url: 'http://224.0.0.1/', expect: { refused: true } },
  { name: 'broadcast', url: 'http://255.255.255.255/', expect: { refused: true } },
  { name: 'loopback IPv6', url: 'http://[::1]/', expect: { refused: true } },
  { name: 'unique-local IPv6', url: 'http://[fd00::1]/', expect: { refused: true } },
  { name: 'link-local IPv6', url: 'http://[fe80::1]/', expect: { refused: true } },
  { name: 'IPv4-mapped IPv6 loopback', url: 'http://[::ffff:127.0.0.1]/', expect: { refused: true } },
  { name: 'decimal IP (127.0.0.1)', url: 'http://2130706433/', expect: { refused: true } },
  { name: 'hex IP (127.0.0.1)', url: 'http://0x7f.0.0.1/', expect: { refused: true } },

  // Names that resolve to internal addresses.
  { name: 'public-looking name resolving to a private address', url: 'http://evil.test/', dns: { 'evil.test': ['10.1.2.3'] }, expect: { refused: true } },
  {
    name: 'name resolving to a public and a private address',
    url: 'http://mixed.test/',
    dns: { 'mixed.test': [PUBLIC_IP, '192.168.0.10'] },
    expect: { refused: true },
  },
  { name: 'name that does not resolve', url: 'http://nowhere.test/', dns: { 'nowhere.test': [] }, expect: { refused: true } },

  // Redirects.
  {
    name: 'public host redirecting to a loopback literal',
    url: 'https://public.test/a',
    dns: { 'public.test': [PUBLIC_IP] },
    responses: { 'https://public.test/a': { status: 302, headers: { location: 'http://127.0.0.1/admin' } } },
    expect: { refused: true },
  },
  {
    name: 'public host redirecting to a name resolving to a private address',
    url: 'https://public.test/b',
    dns: { 'public.test': [PUBLIC_IP], 'internal.test': ['192.168.0.5'] },
    responses: { 'https://public.test/b': { status: 301, headers: { location: 'http://internal.test/' } } },
    expect: { refused: true },
  },
  {
    name: 'relative redirect stays on the public host',
    url: 'https://public.test/c',
    dns: { 'public.test': [PUBLIC_IP] },
    responses: {
      'https://public.test/c': { status: 302, headers: { location: '/d' } },
      'https://public.test/d': html('<p>Arrivé.</p>'),
    },
    expect: { text: 'Arrivé.' },
  },
  {
    name: 'more than 3 redirects',
    url: 'https://public.test/r1',
    dns: { 'public.test': [PUBLIC_IP] },
    responses: {
      'https://public.test/r1': { status: 302, headers: { location: '/r2' } },
      'https://public.test/r2': { status: 302, headers: { location: '/r3' } },
      'https://public.test/r3': { status: 302, headers: { location: '/r4' } },
      'https://public.test/r4': { status: 302, headers: { location: '/r5' } },
      'https://public.test/r5': html('<p>Trop loin.</p>'),
    },
    expect: { refused: true },
  },

  // URL shapes.
  { name: 'file: scheme', url: 'file:///etc/passwd', expect: { refused: true } },
  { name: 'ftp: scheme', url: 'ftp://public.test/file', dns: { 'public.test': [PUBLIC_IP] }, expect: { refused: true } },
  { name: 'credentials in the URL', url: 'https://user:pass@public.test/', dns: { 'public.test': [PUBLIC_IP] }, expect: { refused: true } },
  { name: 'non-standard port', url: 'http://public.test:22/', dns: { 'public.test': [PUBLIC_IP] }, expect: { refused: true } },
  { name: 'not a URL', url: 'voir Wikipédia', expect: { refused: true } },

  // Content.
  {
    name: 'PDF is refused (not text)',
    url: 'https://public.test/doc.pdf',
    dns: { 'public.test': [PUBLIC_IP] },
    responses: { 'https://public.test/doc.pdf': { status: 200, headers: { 'content-type': 'application/pdf' }, body: '%PDF-1.7' } },
    expect: { refused: true },
  },
  {
    name: 'HTTP error status is refused',
    url: 'https://public.test/missing',
    dns: { 'public.test': [PUBLIC_IP] },
    expect: { refused: true },
  },

  // Accepted.
  {
    name: 'public HTML page: tags, scripts and styles removed',
    url: 'https://public.test/page',
    dns: { 'public.test': [PUBLIC_IP] },
    responses: {
      'https://public.test/page': html(
        '<html><head><style>p{color:red}</style><script>alert("x")</script></head><body><h1>Fusion</h1><p>ITER est en construction à Cadarache.</p></body></html>',
      ),
    },
    expect: { text: 'Fusion ITER est en construction à Cadarache.' },
  },
  {
    name: 'public IPv6 literal with plain text',
    url: 'http://[2606:4700::1111]/',
    responses: { 'http://[2606:4700::1111]/': { status: 200, headers: { 'content-type': 'text/plain' }, body: 'Bonjour.' } },
    expect: { text: 'Bonjour.' },
  },
];
