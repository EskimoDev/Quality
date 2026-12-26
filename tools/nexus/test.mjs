// Tests nexus.mjs against a made-up Nexus and a made-up gh. Needs no network and no key.
//   node tools/nexus/test.mjs
//   node tools/nexus/test.mjs serve <port>    keeps the made-up Nexus running, to try the upload action on it
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { createHash, randomUUID } from 'node:crypto';
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { createServer } from 'node:http';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { checkTexts, diffLines, normalize, parseChangelog } from './nexus.mjs';

const KEY = 'test-key-not-real';
const MOD = '41145786695837';
const VERSION = '0.2.0-beta';
const DESCRIPTION = `[center]Quality's page[/center]

A & B, BepInEx\\plugins.
[img]https://raw.githubusercontent.com/EskimoDev/Quality/main/docs/assets/a.png[/img]
[list]
[*]One
[*]Two
[/list]
[spoiler]
Описание.
[/spoiler]`;
const ENTRIES = ["Quality's first change.", 'A second change.'];

// The way Nexus gives a text back.
const asNexus = text => text.replace(/&/g, '&amp;').replace(/\\/g, '&#92;').replace(/'/g, '&#39;')
    .replace(/^(\[\*\].*)$/gm, '$1[/*]').replace(/\n(\[\/list\])\n/g, '\n$1').replace(/\n/g, '\n<br />');

// A zip with stored, empty-checksum entries. Enough for reading the names.
function makeZip(names) {
    const locals = [], central = [];
    let at = 0;
    for (const name of names) {
        const bytes = Buffer.from(name), local = Buffer.alloc(30), entry = Buffer.alloc(46);
        local.writeUInt32LE(0x04034b50, 0);
        local.writeUInt16LE(bytes.length, 26);
        entry.writeUInt32LE(0x02014b50, 0);
        entry.writeUInt16LE(bytes.length, 28);
        entry.writeUInt32LE(at, 42);
        locals.push(local, bytes);
        central.push(entry, bytes);
        at += 30 + bytes.length;
    }
    const directory = Buffer.concat(central), end = Buffer.alloc(22);
    end.writeUInt32LE(0x06054b50, 0);
    end.writeUInt16LE(names.length, 8);
    end.writeUInt16LE(names.length, 10);
    end.writeUInt32LE(directory.length, 12);
    end.writeUInt32LE(at, 16);
    return Buffer.concat([...locals, directory, end]);
}
const GOOD = ['BepInEx/plugins/Quality/Quality.dll', 'BepInEx/plugins/QualityLib/QualityLib.dll'];

let nexus;
function freshNexus() {
    nexus = {
        version: '0.1.0', description: asNexus('An old page.'), changelogs: {}, uploads: {}, requests: [], failChangelog: 0,
        versions: [{ id: '800', version: '0.1.0', category: 'main', size_in_bytes: 1, file: { id: '900' } }],
    };
}

async function serve(port, print) {
    freshNexus();
    let base;
    const server = createServer(async (request, response) => {
        const chunks = [];
        for await (const chunk of request) chunks.push(chunk);
        const body = Buffer.concat(chunks);
        const url = new URL(request.url, base), path = url.pathname, method = request.method;
        nexus.requests.push(`${method} ${path}`);
        const send = (status, data, headers = {}) => {
            const shown = path.startsWith('/s3/part/') ? '' : `: ${body.toString().slice(0, 300)}`;
            if (print) console.log(`${method} ${path} -> ${status}${body.length ? ` (${body.length} bytes${shown})` : ''}`);
            response.writeHead(status, { 'Content-Type': 'application/json', ...headers });
            response.end(data === undefined ? '' : JSON.stringify(data));
        };
        const ok = (data, status = 200) => send(status, { data });
        let match;

        if (path.startsWith('/raw/')) return send(200);
        // The presigned addresses take no key.
        if (method === 'PUT' && (match = /^\/s3\/part\/([^/]+)\/(\d+)$/.exec(path))) {
            nexus.uploads[match[1]].parts[match[2]] = body.length;
            return send(200, undefined, { ETag: `"part${match[2]}"` });
        }
        if (method === 'POST' && (match = /^\/s3\/complete\/([^/]+)$/.exec(path))) return send(200);

        const given = request.headers.apikey;
        const open = method === 'GET' && (path === `/v3/mods/${MOD}` || path === `/v3/mods/${MOD}/changelogs`);
        if (given ? given !== KEY : !open) return send(401, { detail: 'Unauthorized' });
        const json = () => JSON.parse(body.toString());

        if (path === `/v3/mods/${MOD}` && method === 'GET') {
            const main = nexus.versions.find(v => v.category === 'main');
            return ok({ id: MOD, version: nexus.version, description: nexus.description, main_file_version: main ? { id: main.id } : null });
        }
        if (path === `/v3/mods/${MOD}` && method === 'PATCH') {
            nexus.description = asNexus(json().description);
            return send(204);
        }
        if (path === `/v3/mods/${MOD}/changelogs` && method === 'GET')
            return ok(Object.entries(nexus.changelogs).map(([version, entries]) => ({ version, entries })));
        if (path === `/v3/mods/${MOD}/changelogs` && method === 'POST') {
            // The answer repeats the key, to see that it is never printed.
            if (nexus.failChangelog-- > 0) return send(500, { detail: `Broken for ${given}` });
            const { version, changelog } = json();
            (nexus.changelogs[version] ??= []).push(...changelog.split('\n').map(line => line.replace(/'/g, '&#39;')));
            return ok({ version, changelog }, 201);
        }
        if (path === `/v3/mods/${MOD}/files`) return ok({ mod_files: [{ id: '900', name: 'Quality', is_active: true }] });
        if (method === 'GET' && (match = /^\/v3\/mod-file-versions\/(\d+)$/.exec(path))) {
            const found = nexus.versions.find(v => v.id === match[1]);
            return found ? ok(found) : send(404, { detail: 'Not found' });
        }
        if (path === '/v3/mod-files/900/versions' && method === 'GET') return ok({ versions: nexus.versions });
        if (path === '/v3/uploads/multipart' && method === 'POST') {
            const id = randomUUID(), size = Number(json().size_bytes), part = 1024 * 1024;
            nexus.uploads[id] = { size, parts: {} };
            return ok({
                id, state: 'created', user: { id: '1' }, part_size_bytes: part,
                part_presigned_urls: Array.from({ length: Math.ceil(size / part) }, (_, i) => `${base}/s3/part/${id}/${i + 1}`),
                complete_presigned_url: `${base}/s3/complete/${id}`,
            }, 201);
        }
        if ((match = /^\/v3\/uploads\/([^/]+)(\/finalise)?$/.exec(path)) && nexus.uploads[match[1]])
            return ok({ id: match[1], user: { id: '1' }, state: 'available' });
        if (path === '/v3/mod-files/900/versions' && method === 'POST') {
            const wanted = json(), upload = nexus.uploads[wanted.upload_id];
            if (wanted.archive_existing_file) for (const v of nexus.versions) if (v.category === 'main') v.category = 'archived';
            const id = String(801 + nexus.versions.length);
            const size = Object.values(upload.parts).reduce((a, b) => a + b, 0);
            nexus.versions.push({ id, version: wanted.version, name: wanted.name, category: wanted.file_category, size_in_bytes: size, file: { id: '900' } });
            if (wanted.update_mod_version) nexus.version = wanted.version;
            return ok({ file: { id: '900' }, version: { id, position: '2' } }, 201);
        }
        send(404, { detail: 'No such page' });
    });
    await new Promise(done => server.listen(port, '127.0.0.1', done));
    base = `http://127.0.0.1:${server.address().port}`;
    return { base, server };
}

const FAKE_GH = `import { copyFileSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
const args = process.argv.slice(2), at = name => new URL(name, import.meta.url);
const release = JSON.parse(readFileSync(at('release.json'), 'utf8'));
if (args[0] === 'api') process.stdout.write('<Version>' + release.props + '</Version>');
else if (args[1] === 'view') process.stdout.write(JSON.stringify(release));
else {
    const file = args[args.indexOf('--pattern') + 1];
    copyFileSync(at(file), join(args[args.indexOf('--dir') + 1], file));
}
`;

async function tests() {
    const folder = mkdtempSync(join(tmpdir(), 'nexus-test-'));
    const { base, server } = await serve(0);
    const seen = []; // Everything that was printed or written.
    let count = 0;

    function setUp({ names = GOOD, hash, version = VERSION, written = version } = {}) {
        const zip = makeZip(names);
        const real = createHash('sha256').update(zip).digest('hex');
        writeFileSync(join(folder, 'gh.mjs'), FAKE_GH);
        writeFileSync(join(folder, `Quality-${version}.zip`), zip);
        writeFileSync(join(folder, 'release.json'), JSON.stringify({
            isDraft: false, props: '0.2.0', body: `SHA-256\n${hash ?? real}  Quality-${version}.zip`,
            assets: [{ name: `Quality-${version}.zip`, digest: `sha256:${hash ?? real}` }],
        }));
        writeFileSync(join(folder, 'description.txt'), DESCRIPTION.replace(/\n/g, '\r\n'));
        writeFileSync(join(folder, 'changelog.txt'), `${written}\n\n${ENTRIES.join('\n')}\n`);
    }

    async function script(mode, { publish = false, key = KEY, version = VERSION } = {}) {
        const out = join(folder, `output-${++count}`), summary = join(folder, `summary-${count}`);
        writeFileSync(out, '');
        writeFileSync(summary, '');
        const env = {
            ...process.env, VERSION: version, PUBLISH: String(publish), NEXUSMODS_API_KEY: key,
            NEXUSMODS_API_BASE: `${base}/v3`, NEXUS_RAW_BASE: `${base}/raw`, NEXUS_GH: join(folder, 'gh.mjs'), NEXUS_DIR: folder,
            NEXUS_WAIT_MS: '1', RUNNER_TEMP: folder, GITHUB_OUTPUT: out, GITHUB_STEP_SUMMARY: summary, GITHUB_REPOSITORY: 'EskimoDev/Quality',
        };
        const child = spawn(process.execPath, [fileURLToPath(new URL('nexus.mjs', import.meta.url)), mode], { env });
        let log = '';
        child.stdout.on('data', data => log += data);
        child.stderr.on('data', data => log += data);
        const code = await new Promise(done => child.on('close', done));
        const written = readFileSync(out, 'utf8');
        seen.push(log, written, readFileSync(summary, 'utf8'));
        const outputs = Object.fromEntries([...written.matchAll(/^(\w+)<<(\S+)\n([\s\S]*?)\n\2$/gm)].map(m => [m[1], m[3]]));
        return { code, log, outputs };
    }

    // What the upload action does.
    async function upload(outputs) {
        const call = async (method, path, body) => {
            const answer = await fetch(`${base}/v3${path}`, { method, headers: { apikey: KEY }, body: body && JSON.stringify(body) });
            assert.ok(answer.ok, `${method} ${path} answered ${answer.status}`);
            return (await answer.json()).data;
        };
        const zip = readFileSync(outputs.zip);
        const made = await call('POST', '/uploads/multipart', { filename: 'a.zip', size_bytes: String(zip.length) });
        await fetch(made.part_presigned_urls[0], { method: 'PUT', body: zip });
        await fetch(made.complete_presigned_url, { method: 'POST', body: '<CompleteMultipartUpload/>' });
        await call('POST', `/uploads/${made.id}/finalise`);
        await call('POST', `/mod-files/${outputs.file_id}/versions`, {
            upload_id: made.id, name: outputs.display_name, version: outputs.version, file_category: 'main',
            archive_existing_file: true, update_mod_version: true,
        });
    }

    async function publish() {
        const checked = await script('check', { publish: true });
        assert.equal(checked.code, 0, checked.log);
        if (checked.outputs.upload === 'true') await upload(checked.outputs);
        return { checked, finished: await script('finish', { publish: true }) };
    }

    const sent = start => nexus.requests.filter(r => r.startsWith(start)).length;
    const writes = () => nexus.requests.filter(r => !r.startsWith('GET '));
    const fails = async (words, options) => {
        const result = await script('check', options);
        assert.equal(result.code, 1, result.log);
        assert.match(result.log, words);
        assert.deepEqual(writes(), []);
    };

    async function test(name, body) {
        freshNexus();
        setUp();
        await body();
        console.log(`ok  ${name}`);
    }

    try {
        await test('a first publish', async () => {
            const { checked, finished } = await publish();
            assert.equal(checked.outputs.upload, 'true');
            assert.equal(checked.outputs.file_id, '900');
            assert.equal(checked.outputs.display_name, 'Quality 0.2.0 Beta');
            assert.match(checked.log, /The key works\./);
            assert.match(checked.log, /\+ A second change\./);
            assert.match(checked.log, /- An old page\./);
            assert.equal(finished.code, 0, finished.log);
            assert.equal(nexus.version, VERSION);
            assert.equal(nexus.changelogs[VERSION].length, 2);
        });

        await test('running again changes nothing', async () => {
            await publish();
            const before = writes().length;
            const { checked, finished } = await publish();
            assert.equal(checked.outputs.upload, 'false');
            assert.match(checked.log, /Description: no change\./);
            assert.match(checked.log, /Changelog: already there\./);
            assert.equal(finished.code, 0, finished.log);
            assert.equal(writes().length, before);
        });

        await test('the changelog fails once, the next run does what is missing', async () => {
            nexus.failChangelog = 1;
            const first = await publish();
            assert.equal(first.finished.code, 1);
            assert.match(first.finished.log, /answered 500/);
            assert.equal(sent(`POST /v3/mods/${MOD}/changelogs`), 1);
            assert.equal(sent('PATCH'), 0);
            const second = await publish();
            assert.equal(second.checked.outputs.upload, 'false');
            assert.equal(second.finished.code, 0, second.finished.log);
            assert.equal(sent('POST /v3/mod-files/900/versions'), 1);
            assert.equal(nexus.changelogs[VERSION].length, 2);
        });

        await test('another file under the same version is left alone', async () => {
            nexus.versions[0].version = VERSION;
            await fails(/Nothing is published/, { publish: true });
        });

        await test('a check without a key warns', async () => {
            const result = await script('check', { key: '' });
            assert.equal(result.code, 0, result.log);
            assert.match(result.log, /::warning::/);
            assert.equal(result.outputs.upload, 'false');
        });

        await test('publishing without a key fails', () => fails(/needs the key/, { publish: true, key: '' }));
        await test('a wrong key fails', () => fails(/The key does not work/, { key: 'wrong-key' }));

        await test('a wrong SHA-256 fails', async () => {
            setUp({ hash: '0'.repeat(64) });
            await fails(/SHA-256/);
        });

        await test('an installer in the zip fails', async () => {
            setUp({ names: [...GOOD, 'BepInEx/plugins/Quality/Setup.exe'] });
            await fails(/Setup\.exe/);
        });

        await test('a wrong version in changelog.txt fails', async () => {
            setUp({ written: '0.1.0' });
            await fails(/changelog\.txt is for/);
        });

        await test('the version has to match Directory.Build.props', async () => {
            for (const version of ['0.3.0', '0.3.0-beta']) {
                setUp({ version });
                await fails(/Directory\.Build\.props/, { version });
            }
        });

        await test('the page as Nexus returns it counts as the same', async () => {
            const back = asNexus(DESCRIPTION);
            assert.match(back, /<br \/>/);
            assert.match(back, /&#92;/);
            assert.match(back, /\[\/\*\]/);
            assert.equal(normalize(back), normalize(DESCRIPTION));
            assert.deepEqual(diffLines(back, DESCRIPTION), []);
            assert.deepEqual(diffLines(back, DESCRIPTION.replace('Two', 'Three')), ['- [*]Two', '+ [*]Three']);
        });

        await test('the real texts pass', async () => {
            const read = file => readFileSync(new URL(file, import.meta.url), 'utf8').replace(/\r/g, '');
            const { version, entries } = parseChangelog(read('changelog.txt'));
            checkTexts(version, read('description.txt'), entries);
        });

        await test('a check only reads', async () => {
            const result = await script('check');
            assert.equal(result.code, 0, result.log);
            assert.deepEqual(writes(), []);
        });

        await test('the key is never printed', async () => {
            const all = seen.join('\n');
            assert.match(all, /Broken for \*\*\*/);
            assert.ok(!all.includes(KEY) && !all.includes('wrong-key'));
        });
    } finally {
        server.close();
        server.closeAllConnections();
        rmSync(folder, { recursive: true, force: true });
    }
}

if (process.argv[2] === 'serve') {
    const { base } = await serve(Number(process.argv[3] || 8765), true);
    console.log(`Made-up Nexus at ${base}. Stop it with Ctrl+C.`);
    console.log(`For the upload action: NEXUSMODS_API_BASE=${base}/v3, api_key ${KEY}, file_id 900`);
} else {
    await tests();
    console.log('All tests passed.');
}
