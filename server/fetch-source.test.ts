// Source fetching of the expert flow: never reach an internal address (cases in test-cases/ssrf.ts).

import assert from 'node:assert/strict';
import { describe, test } from 'vitest';
import { fetchSourceText, isPublicAddress, SourceRefused, type PinnedGet, type Resolve } from './fetch-source.ts';
import { SSRF_CASES, type FakeResponse } from './test-cases/ssrf.ts';

/** A fake network: DNS answers and HTTP responses from a case. Records every connection the code makes. */
function fakeNetwork(dns: Record<string, string[]> = {}, responses: Record<string, FakeResponse> = {}) {
  const connections: { url: string; address: string }[] = [];
  const resolve: Resolve = async (host) => {
    if (!(host in dns)) throw new Error(`ENOTFOUND ${host}`);
    return dns[host]!;
  };
  const get: PinnedGet = async (url, address) => {
    connections.push({ url: url.href, address });
    const response = responses[url.href] ?? { status: 404, headers: { 'content-type': 'text/plain' }, body: 'Not found' };
    const bytes = new TextEncoder().encode(response.body ?? '');
    return {
      status: response.status,
      headers: response.headers ?? {},
      body: (async function* () {
        yield bytes;
      })(),
    };
  };
  return { resolve, get, connections };
}

describe('SSRF cases', () => {
  for (const c of SSRF_CASES) {
    test(c.name, async () => {
      const net = fakeNetwork(c.dns, c.responses);
      const result = fetchSourceText(c.url, { resolve: net.resolve, get: net.get });
      if ('refused' in c.expect) {
        await assert.rejects(result, SourceRefused);
        // Whatever was refused, no connection went to an internal address.
        for (const { address } of net.connections) assert.ok(isPublicAddress(address), `connected to ${address}`);
      } else {
        assert.equal(await result, c.expect.text);
      }
    });
  }
});

describe('fetchSourceText', () => {
  test('connects to the address it checked (no second DNS lookup between check and connection)', async () => {
    const net = fakeNetwork({ 'public.test': ['93.184.215.14'] }, {
      'https://public.test/': { status: 200, headers: { 'content-type': 'text/plain' }, body: 'ok' },
    });
    await fetchSourceText('https://public.test/', { resolve: net.resolve, get: net.get });
    assert.deepEqual(net.connections, [{ url: 'https://public.test/', address: '93.184.215.14' }]);
  });

  test('stops reading after maxBytes', async () => {
    const big = 'a'.repeat(5_000);
    const net = fakeNetwork({ 'public.test': ['93.184.215.14'] }, {
      'https://public.test/': { status: 200, headers: { 'content-type': 'text/plain' }, body: big },
    });
    const text = await fetchSourceText('https://public.test/', { resolve: net.resolve, get: net.get, maxBytes: 1_000 });
    assert.ok(text.length <= 1_000);
  });

  test('returns at most 20 000 characters', async () => {
    const net = fakeNetwork({ 'public.test': ['93.184.215.14'] }, {
      'https://public.test/': { status: 200, headers: { 'content-type': 'text/plain' }, body: 'b'.repeat(30_000) },
    });
    const text = await fetchSourceText('https://public.test/', { resolve: net.resolve, get: net.get });
    assert.equal(text.length, 20_000);
  });

  test('an aborted signal rejects without connecting', async () => {
    const net = fakeNetwork({ 'public.test': ['93.184.215.14'] });
    const controller = new AbortController();
    controller.abort();
    await assert.rejects(fetchSourceText('https://public.test/', { resolve: net.resolve, get: net.get, signal: controller.signal }));
    assert.equal(net.connections.length, 0);
  });

  test('isPublicAddress', () => {
    for (const ip of ['8.8.8.8', '93.184.215.14', '2606:4700::1111']) assert.equal(isPublicAddress(ip), true, ip);
    for (const ip of ['127.0.0.1', '10.0.0.1', '172.16.0.1', '192.168.0.1', '169.254.1.1', '100.64.0.1', '0.0.0.0', '::1', '::', 'fd12::1', 'fe80::1', '::ffff:10.0.0.1', '224.0.0.1'])
      assert.equal(isPublicAddress(ip), false, ip);
  });
});
