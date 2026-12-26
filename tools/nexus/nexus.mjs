// Puts a finished release on the Nexus Mods page. See .github/workflows/nexus.yml.
//   node tools/nexus/nexus.mjs check    changes nothing and says what publishing would change
//   node tools/nexus/nexus.mjs finish   adds the changelog, replaces the description and checks the page
import { execFile } from 'node:child_process';
import { createHash, randomUUID } from 'node:crypto';
import { appendFileSync, mkdtempSync, readFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { promisify } from 'node:util';

const MOD = '41145786695837'; // The id in the API, not the number in the page address.
const NAME = /^[a-zA-Z0-9 _'().-]+$/;
const run = promisify(execFile);

export function displayName(version) {
    return `Quality ${version.replace(/-beta$/, ' Beta')}`;
}

export function parseChangelog(text) {
    const [version, ...rest] = text.replace(/^\uFEFF/, '').split('\n').map(line => line.trim());
    return { version, entries: rest.filter(line => line) };
}

export function propsVersion(xml) {
    return /<Version>([^<]+)<\/Version>/.exec(xml)?.[1].trim();
}

// Nexus gives text back a little changed. These take the changes out again.
function clean(text) {
    const named = { amp: '&', lt: '<', gt: '>', quot: '"', apos: "'", nbsp: ' ' };
    return text.replace(/<br\s*\/?>/gi, '').replace(/\[\/\*\]/g, '')
        .replace(/&(?:#(\d+)|#x([0-9a-f]+)|(amp|lt|gt|quot|apos|nbsp));/gi, (all, dec, hex, name) =>
            name ? named[name.toLowerCase()] : String.fromCodePoint(parseInt(dec ?? hex, dec ? 10 : 16)));
}

export function normalize(text) {
    return clean(text ?? '').replace(/\s+/g, '');
}

export function descriptionLines(text) {
    return clean(text ?? '')
        .replace(/\[\/?(list|spoiler)(=[^\]]*)?\]/g, '\n$&\n')
        .replace(/\[\*\]/g, '\n$&')
        .split('\n').map(line => line.trim()).filter(line => line);
}

// The lines that differ: "- " is only on the page, "+ " is only in our text.
export function diffLines(live, ours) {
    const a = descriptionLines(live), b = descriptionLines(ours);
    const ka = a.map(normalize), kb = b.map(normalize);
    const same = Array.from({ length: a.length + 1 }, () => new Array(b.length + 1).fill(0));
    for (let i = a.length - 1; i >= 0; i--)
        for (let j = b.length - 1; j >= 0; j--)
            same[i][j] = ka[i] === kb[j] ? same[i + 1][j + 1] + 1 : Math.max(same[i + 1][j], same[i][j + 1]);
    const out = [];
    for (let i = 0, j = 0; i < a.length || j < b.length;) {
        if (i < a.length && j < b.length && ka[i] === kb[j]) { i++; j++; }
        else if (i < a.length && (j === b.length || same[i + 1][j] >= same[i][j + 1])) out.push(`- ${a[i++]}`);
        else out.push(`+ ${b[j++]}`);
    }
    return out;
}

// The names in a zip, read from its central directory.
export function zipNames(zip) {
    let end = zip.length - 22;
    while (end >= 0 && zip.readUInt32LE(end) !== 0x06054b50) end--;
    if (end < 0) throw new Error('The zip is damaged: it has no directory.');
    const names = [];
    let at = zip.readUInt32LE(end + 16);
    for (let left = zip.readUInt16LE(end + 10); left > 0; left--) {
        if (zip.readUInt32LE(at) !== 0x02014b50) throw new Error('The zip is damaged: its directory is wrong.');
        const length = zip.readUInt16LE(at + 28);
        names.push(zip.toString('utf8', at + 46, at + 46 + length));
        at += 46 + length + zip.readUInt16LE(at + 30) + zip.readUInt16LE(at + 32);
    }
    return names;
}

export function checkZip(names) {
    for (const name of names) {
        if (!/^BepInEx\/plugins\/(Quality|QualityLib)\//.test(name) || name.includes('..') || name.includes('\\'))
            throw new Error(`The zip has ${name}, which is outside the two plugin folders.`);
        if (/\.(exe|bat|cmd|ps1|msi)$/i.test(name)) throw new Error(`The zip has ${name}. Nexus gets no programs or scripts.`);
    }
    for (const needed of ['BepInEx/plugins/Quality/Quality.dll', 'BepInEx/plugins/QualityLib/QualityLib.dll'])
        if (!names.includes(needed)) throw new Error(`The zip has no ${needed}.`);
}

export function checkTexts(version, description, entries) {
    const name = displayName(version);
    if (name.length > 50 || !NAME.test(name)) throw new Error(`The file name "${name}" is too long or has odd characters.`);
    if (version.length > 50 || !/^[a-zA-Z0-9.-]+$/.test(version)) throw new Error('The version is too long or has odd characters.');
    if (!description.trim()) throw new Error('description.txt is empty.');
    const changelog = entries.join('\n');
    if (!changelog || changelog.length > 65535) throw new Error('changelog.txt needs 1 to 65535 characters of changes.');
    for (const [file, text] of [['description.txt', description], ['changelog.txt', changelog]]) {
        const bad = /installer|установщик|claude\.ai|github\.com\/[^\s[\]]*\/releases\/[^\s[\]]*download/i.exec(text);
        if (bad) throw new Error(`${file} must not have "${bad[0]}" in it.`);
    }
}

function settings(env) {
    return {
        version: env.VERSION ?? '',
        publish: env.PUBLISH === 'true',
        key: (env.NEXUSMODS_API_KEY ?? '').trim(),
        base: env.NEXUSMODS_API_BASE?.trim() || 'https://api.nexusmods.com/v3',
        raw: env.NEXUS_RAW_BASE || 'https://raw.githubusercontent.com',
        repo: env.GITHUB_REPOSITORY || 'EskimoDev/Quality',
        texts: env.NEXUS_DIR || fileURLToPath(new URL('.', import.meta.url)),
        temp: env.RUNNER_TEMP || tmpdir(),
        wait: Number(env.NEXUS_WAIT_MS ?? 5000),
        gh: env.NEXUS_GH, // A node script that stands in for gh in the test.
    };
}

const sleep = ms => new Promise(done => setTimeout(done, ms));

async function get(set, url, headers) {
    for (let attempt = 1; ; attempt++) {
        const answer = await fetch(url, { headers });
        if (attempt > 3 || (answer.status !== 429 && answer.status < 500)) return answer;
        await sleep(set.wait * attempt);
    }
}

// Only a GET is tried again by itself.
async function api(set, method, path, body) {
    const headers = { 'User-Agent': 'quality-release', Accept: 'application/json' };
    if (set.key) headers.apikey = set.key;
    if (body) headers['Content-Type'] = 'application/json';
    const url = set.base + path;
    const answer = method === 'GET' ? await get(set, url, headers) : await fetch(url, { method, headers, body: JSON.stringify(body) });
    const text = await answer.text();
    if (!answer.ok) {
        const wrongKey = set.key && (answer.status === 401 || answer.status === 403) ? 'The key does not work. ' : '';
        const short = hide(set, text).replace(/\s+/g, ' ').slice(0, 300);
        throw new Error(`${wrongKey}${method} ${path} answered ${answer.status}: ${short}`);
    }
    return text ? JSON.parse(text).data : undefined;
}

function hide(set, text) {
    return set.key ? text.replaceAll(set.key, '***') : text;
}

async function gh(set, ...args) {
    const [program, first] = set.gh ? [process.execPath, [set.gh]] : ['gh', []];
    try {
        return (await run(program, [...first, ...args], { maxBuffer: 1e8 })).stdout;
    } catch (error) {
        throw new Error(`gh ${args[0]} ${args[1]} failed: ${String(error.stderr || error.message).replace(/\s+/g, ' ').slice(0, 300)}`);
    }
}

const text = (set, file) => readFileSync(join(set.texts, file), 'utf8').replace(/\r/g, '');

// Checks the release and the two texts. Changes nothing.
async function release(set) {
    const { version } = set;
    if (!/^\d+\.\d+\.\d+(-beta)?$/.test(version)) throw new Error('The version must look like 1.2.3 or 1.2.3-beta.');
    const { version: written, entries } = parseChangelog(text(set, 'changelog.txt'));
    if (written !== version) throw new Error(`changelog.txt is for "${written}", not ${version}.`);
    const description = text(set, 'description.txt').trimEnd();
    checkTexts(version, description, entries);

    const tag = `v${version}`;
    const found = JSON.parse(await gh(set, 'release', 'view', tag, '--repo', set.repo, '--json', 'assets,body,isDraft'));
    if (found.isDraft) throw new Error(`The release ${tag} is still a draft.`);
    // "-beta" is only part of the names, never of the version in the code.
    const props = await gh(set, 'api', `repos/${set.repo}/contents/src/Directory.Build.props?ref=${tag}`, '-H', 'Accept: application/vnd.github.raw+json');
    if (propsVersion(props) !== version.replace('-beta', '')) throw new Error(`Directory.Build.props of ${tag} says ${propsVersion(props)}, which does not fit ${version}.`);
    const file = `Quality-${version}.zip`;
    const asset = found.assets.find(a => a.name === file);
    if (!asset) throw new Error(`The release ${tag} has no ${file}.`);
    const folder = mkdtempSync(join(set.temp, 'nexus-'));
    await gh(set, 'release', 'download', tag, '--repo', set.repo, '--pattern', file, '--dir', folder);
    const path = join(folder, file);
    const zip = readFileSync(path);
    const hash = createHash('sha256').update(zip).digest('hex');
    if (asset.digest !== `sha256:${hash}`) throw new Error(`The SHA-256 of ${file} is not the one GitHub has for it.`);
    if (!found.body.toLowerCase().includes(hash)) throw new Error(`The SHA-256 of ${file} is not in the release text.`);
    checkZip(zipNames(zip));

    for (const [url] of description.matchAll(/https:\/\/raw\.githubusercontent\.com\/[^\s[\]"]+/g)) {
        const answer = await get(set, url.replace('https://raw.githubusercontent.com', set.raw));
        await answer.arrayBuffer();
        if (answer.status !== 200) throw new Error(`The picture ${url} answered ${answer.status}.`);
    }
    return { description, entries, path, size: zip.length };
}

// The updatable file on the mod page and its versions. Needs the key.
async function nexusFile(set, mod) {
    let id;
    if (mod.main_file_version) id = (await api(set, 'GET', `/mod-file-versions/${mod.main_file_version.id}`)).file.id;
    else {
        // Right after an upload there may be no main version until Nexus has scanned it.
        const active = (await api(set, 'GET', `/mods/${MOD}/files`)).mod_files.filter(f => f.is_active);
        if (active.length !== 1) throw new Error(`Nexus has ${active.length} active files, so it is not clear which one to update.`);
        id = active[0].id;
    }
    const { versions } = await api(set, 'GET', `/mod-files/${id}/versions`);
    const same = versions.filter(v => v.version === set.version);
    return { id, versions, there: same.find(v => v.category === 'main') ?? same[0] };
}

async function changelogOf(set) {
    for (let page = 1; ; page++) {
        const list = await api(set, 'GET', `/mods/${MOD}/changelogs?page=${page}&page_size=100`);
        const found = list.find(c => c.version === set.version);
        if (found || list.length < 100) return found?.entries ?? [];
    }
}

function wrongFile(set, there, size) {
    if (!there) return [`Version ${set.version} is not among the file's versions.`];
    const wrong = [];
    if (there.category !== 'main') wrong.push(`Version ${set.version} is in "${there.category}", not "main".`);
    if (Number(there.size_in_bytes) !== size) wrong.push(`The file on Nexus has ${there.size_in_bytes} bytes, the release has ${size}.`);
    return wrong;
}

const sameEntries = (a, b) => a.map(normalize).filter(x => x).join('\n') === b.map(normalize).join('\n');

function output(name, value) {
    if (!process.env.GITHUB_OUTPUT) return;
    const end = `end-${randomUUID()}`;
    appendFileSync(process.env.GITHUB_OUTPUT, `${name}<<${end}\n${value}\n${end}\n`);
}

async function check(set) {
    const ours = await release(set);
    if (!set.key && set.publish) throw new Error('Publishing needs the key. Add the secret NEXUSMODS_API_KEY.');
    const mod = await api(set, 'GET', `/mods/${MOD}`);
    const file = set.key ? await nexusFile(set, mod) : undefined;
    const changelog = await changelogOf(set);
    if (file?.there && set.publish) {
        const wrong = wrongFile(set, file.there, ours.size);
        if (wrong.length) throw new Error(`${wrong.join(' ')} Nothing is published.`);
    }

    const plan = [`Plan for ${displayName(set.version)}`, ''];
    if (!file) plan.push('File: unknown without the key.');
    else if (file.there) plan.push('File: already on Nexus, no upload.');
    else {
        const old = file.versions.filter(v => v.category === 'main').map(v => v.version).join(', ') || 'none';
        plan.push(`File: upload Quality-${set.version}.zip, ${ours.size} bytes. Main file ${old} is archived.`);
    }
    plan.push(`Version of the mod: ${mod.version} to ${set.version}`, '');
    if (!changelog.length) plan.push('Changelog: add these lines', ...ours.entries.map(line => `+ ${line}`));
    else if (sameEntries(changelog, ours.entries)) plan.push('Changelog: already there.');
    else plan.push('Changelog: Nexus has other lines for this version. They are not changed, so finishing will fail.');
    plan.push('');
    if (normalize(mod.description) === normalize(ours.description)) plan.push('Description: no change.');
    else plan.push('Description: replace it', ...diffLines(mod.description, ours.description));

    const shown = hide(set, plan.join('\n'));
    console.log(shown);
    if (process.env.GITHUB_STEP_SUMMARY) appendFileSync(process.env.GITHUB_STEP_SUMMARY, `~~~~text\n${shown}\n~~~~\n`);
    if (set.key) console.log('The key works.');
    else console.log('::warning::There is no key, so the file on Nexus was not checked.');
    output('upload', Boolean(file && !file.there));
    output('file_id', file?.id ?? '');
    output('zip', ours.path);
    output('version', set.version);
    output('display_name', displayName(set.version));
}

// Tries until there is nothing wrong. Nexus can take a moment to show a change.
async function until(set, look) {
    for (let attempt = 1; ; attempt++) {
        const wrong = await look();
        if (!wrong.length) return;
        if (attempt === 12) throw new Error(wrong.join(' '));
        await sleep(set.wait);
    }
}

async function finish(set) {
    if (!set.key) throw new Error('Publishing needs the key. Add the secret NEXUSMODS_API_KEY.');
    const ours = await release(set);
    const readMod = () => api(set, 'GET', `/mods/${MOD}`);
    const file = async mod => wrongFile(set, (await nexusFile(set, mod)).there, ours.size);

    // Without the right file, the page stays as it is.
    await until(set, async () => file(await readMod()));

    if ((await changelogOf(set)).length) console.log('Changelog: already there.');
    else {
        await api(set, 'POST', `/mods/${MOD}/changelogs`, { version: set.version, changelog: ours.entries.join('\n') });
        console.log('Changelog: added.');
    }
    if (normalize((await readMod()).description) === normalize(ours.description)) console.log('Description: no change.');
    else {
        await api(set, 'PATCH', `/mods/${MOD}`, { description: ours.description });
        console.log('Description: replaced.');
    }

    await until(set, async () => {
        const mod = await readMod();
        const wrong = await file(mod);
        if (mod.version !== set.version) wrong.push(`The mod's version is ${mod.version}, not ${set.version}.`);
        if (!sameEntries(await changelogOf(set), ours.entries)) wrong.push('The changelog on Nexus does not match changelog.txt.');
        if (normalize(mod.description) !== normalize(ours.description)) wrong.push('The description on Nexus does not match description.txt.');
        return wrong;
    });
    console.log(`${displayName(set.version)} is on Nexus and everything matches.`);
}

async function main(mode) {
    const set = settings(process.env);
    try {
        if (mode === 'check') await check(set);
        else if (mode === 'finish') await finish(set);
        else throw new Error('Say "check" or "finish".');
    } catch (error) {
        const cause = error.cause?.message ? `: ${error.cause.message}` : '';
        console.log(`::error::${hide(set, error.message + cause).replace(/\s+/g, ' ')}`);
        process.exitCode = 1;
    }
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) await main(process.argv[2]);
