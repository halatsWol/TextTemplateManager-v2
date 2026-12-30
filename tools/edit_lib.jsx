// Used by apply_edits.mjs: changes single clips of the open project, everything else stays as it is.
var TPS = 254016000000;
function T(s) { var t = new Time(); t.seconds = Math.round(s * 30) / 30; return t; }
function seqNamed(n) { for (var i = 0; i < app.project.sequences.numSequences; i++) if (app.project.sequences[i].name === n) return app.project.sequences[i]; throw new Error('no sequence ' + n); }
function at(track, start, name) { for (var i = 0; i < track.clips.numItems; i++) if (Math.abs(track.clips[i].start.seconds - start) < .01 && track.clips[i].name === name) return track.clips[i]; return null; }
function prop(clip, comp, name) {
    for (var c = 0; c < clip.components.numItems; c++) if (clip.components[c].displayName === comp)
        for (var p = 0; p < clip.components[c].properties.numItems; p++) if (clip.components[c].properties[p].displayName === name) return clip.components[c].properties[p];
    throw new Error('no ' + name + ' on ' + clip.name);
}
function animate(clip, p, keys) {
    var same = true, i, t;
    for (i = 1; i < keys.length; i++) if (String(keys[i][1]) !== String(keys[0][1])) same = false;
    if (p.isTimeVarying()) p.setTimeVarying(false);
    if (same) { p.setValue(keys.length ? keys[0][1] : 100, true); return; }
    p.setTimeVarying(true);
    for (i = 0; i < keys.length; i++) { t = new Time(); t.seconds = clip.inPoint.seconds + Math.round(keys[i][0] * 30) / 30 - clip.start.seconds; p.addKey(t); p.setValueAtKey(t, keys[i][1], false); p.setInterpolationTypeAtKey(t, 5, false); }
}
function keys(clip, c) { if (c.position) animate(clip, prop(clip, 'Motion', 'Position'), c.position); if (c.scale) animate(clip, prop(clip, 'Motion', 'Scale'), c.scale); if (c.opacity) animate(clip, prop(clip, 'Opacity', 'Opacity'), c.opacity); }
function binNamed(n) { var r = app.project.rootItem; for (var i = 0; i < r.children.numItems; i++) if (r.children[i].name === n) return r.children[i]; throw new Error('no bin ' + n); }
function item(e) {
    var b = binNamed({ graphics: 'Graphics', windows: 'Screens', audio: 'Narration' }[e.item.split('/')[0]]), n = e.item.split('/')[1], i;
    for (i = 0; i < b.children.numItems; i++) if (b.children[i].name === n) return b.children[i];
    app.project.importFiles([e.file], true, b, false);
    for (i = 0; i < b.children.numItems; i++) if (b.children[i].name === n) return b.children[i];
    throw new Error('not imported ' + n);
}
function edit(q) {
    var s = seqNamed(q.name), n = 0, i, k, e, tr, c, name, count = 0, after = 0, d;
    function all() { var x = 0; for (var i = 0; i < s.videoTracks.numTracks; i++) x += s.videoTracks[i].clips.numItems; for (i = 0; i < s.audioTracks.numTracks; i++) x += s.audioTracks[i].clips.numItems; return x; }
    count = all();
    var kinds = q.name === 'TTM Tutorial' ? [false, true] : null;
    for (i = 0; i < q.edits.length; i++) {
        e = q.edits[i]; name = e.item.split('/')[1];
        for (k = 0; k < (kinds ? 2 : 1); k++) {
            tr = (kinds ? kinds[k] : e.audio) ? s.audioTracks[e.track] : s.videoTracks[e.track];
            if (e['do'] === 'add') {
                var it = item(e); if (e.clip.end === undefined) e.clip.end = e.start + Math.floor(it.getOutPoint(2).seconds * 30 + .01) / 30;   // narration: its whole length
                d = e.clip.end - e.start; it.setInPoint(T(0), 4); it.setOutPoint(T(d), 4); tr.overwriteClip(it, T(e.start).seconds); it.clearInPoint(4); it.clearOutPoint(4);
                c = at(tr, e.start, name); if (!c) throw new Error('not added ' + name); c.end = T(e.clip.end); keys(c, e.clip); count++; continue;
            }
            c = at(tr, e.start, name);
            if (!c && k) { c = at(tr, e.start + e.by, name); if (c) { if (e.end) c.end = T(e.end); continue; } }      // sound moved along with the picture
            if (!c) throw new Error('not found: ' + name + ' at ' + e.start);
            if (e['do'] === 'remove') { c.remove(false, false); count--; continue; }
            var len = c.end.seconds - c.start.seconds;
            if (e.by) { c.move(T(e.by)); c = at(tr, e.start + e.by, name); if (!c) throw new Error('not moved: ' + name + ' from ' + e.start); if (Math.abs(c.end.seconds - c.start.seconds - len) > .01) throw new Error('length changed: ' + name); }
            if (e.end) { c.end = T(e.end); if (Math.abs(c.end.seconds - T(e.end).seconds) > .01) throw new Error('end is ' + c.end.seconds + ' not ' + e.end + ': ' + name); }
            keys(c, e); n++;
        }
    }
    after = all();
    return q.name + ': ' + (after === count ? 'ok' : 'WRONG clip count ' + after + ' instead of ' + count) + ', ' + n + ' clips changed, now ' + (s.end / TPS).toFixed(2) + ' s (planned ' + q.length.toFixed(2) + ')';
}
