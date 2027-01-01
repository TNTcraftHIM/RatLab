async function matchFiles(files, {zip, dlls}) {
  const unchecked = ({name}) => ({name, status: 'unchecked'});
  const result = {
    zip: {...unchecked(zip), selected: []}, dlls: dlls.map(unchecked), extras: [],
    ok: false, mixed: false, unsupported: false, readError: false, tooMany: files.length > 32
  };
  if (result.tooMany) return result;

  const archives = [], plugins = [];
  for (const file of files) {
    const name = file?.name;
    if (typeof name !== 'string' || !name || file.isDirectory || file.webkitRelativePath ||
        /[\\/:\x00-\x1f\x7f\u202a-\u202e\u2066-\u2069]/.test(name)) {
      result.extras.push(unchecked({name: ''}));
    } else if (/\.zip$/i.test(name)) archives.push(file);
    else if (/\.dll$/i.test(name)) plugins.push(file);
    else result.extras.push(unchecked(file));
  }
  result.mixed = !!(archives.length && plugins.length);

  // null means a known difference. undefined means the file could not be checked.
  async function identify(file, references) {
    const candidates = references.filter(ref => ref.size === file.size);
    if (!candidates.length) return null;
    if (!globalThis.crypto?.subtle?.digest) {
      result.unsupported = true;
      return;
    }
    try {
      const data = await file.arrayBuffer();
      if (data.byteLength !== file.size) throw new Error();
      const digest = await crypto.subtle.digest('SHA-256', data);
      const hex = Array.from(new Uint8Array(digest), n => n.toString(16).padStart(2, '0')).join('');
      return candidates.find(ref => ref.sha256 === hex) || null;
    } catch {
      result.readError = true;
    }
  }

  result.zip.selected = archives.map(file => file.name);
  if (archives.length > 1) result.zip.status = 'duplicate';
  else if (archives.length) {
    const content = await identify(archives[0], [zip]);
    if (content !== undefined) result.zip.status = content ? 'match' : 'mismatch';
  }

  const checks = [];
  for (const file of plugins) {
    const named = dlls.find(ref => ref.name.toLowerCase() === file.name.toLowerCase());
    checks.push({name: file.name, named, content: await identify(file, dlls)});
  }
  if (checks.length) dlls.forEach((ref, i) => {
    // A copy can have a new name, or even the name of a different plugin.
    const group = checks.filter(c => c.named === ref || (!c.named && c.content === ref));
    const row = result.dlls[i], first = group[0];
    if (group.length > 1 || checks.filter(c => c.content === ref).length > 1) row.status = 'duplicate';
    else if (!first) row.status = 'missing';
    else if (first.content !== undefined) {
      row.status = first.named === ref && first.content === ref ? 'match' : 'mismatch';
    }
  });
  for (const {name, named, content} of checks) {
    if (named) continue;
    if (content) result.extras.push({name, status: result.dlls[dlls.indexOf(content)].status});
    else if (/^RatLab\.MapLoader\.dll$/i.test(name)) result.extras.push({name, status: 'retired'});
    else result.extras.push(unchecked({name}));
  }

  const complete = plugins.length > 0 && plugins.length === dlls.length && result.dlls.every(row => row.status === 'match');
  result.ok = !result.mixed && !result.extras.length && !result.unsupported && !result.readError &&
    (result.zip.status === 'match' || complete);
  return result;
}
