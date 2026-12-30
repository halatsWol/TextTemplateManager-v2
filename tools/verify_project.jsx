// Lists what is in the open project: offline media, sequences, frame rate, gaps in the main sequence.
var off = [], n = 0, out = [app.project.path];
function walk(b) { for (var i = 0; i < b.children.numItems; i++) { var c = b.children[i]; if (c.type === 2) walk(c); else { n++; if (!c.isSequence() && c.isOffline()) off.push(c.name); } } }
walk(app.project.rootItem);
out.push(n + ' items, offline: ' + (off.length ? off.join(', ') : 'none'));
for (var i = 0; i < app.project.sequences.numSequences; i++) {
    var s = app.project.sequences[i], g = s.getSettings(), a = 0, v = 0, k;
    for (k = 0; k < s.videoTracks.numTracks; k++) v += s.videoTracks[k].clips.numItems;
    for (k = 0; k < s.audioTracks.numTracks; k++) a += s.audioTracks[k].clips.numItems;
    out.push(s.name + ': ' + g.videoFrameWidth + 'x' + g.videoFrameHeight + ', ' + (254016000000 / Number(g.videoFrameRate.ticks)) + ' fps, ' + (s.end / 254016000000).toFixed(2) + ' s, ' + v + ' video / ' + a + ' audio clips');
    if (s.name === 'TTM Tutorial') for (var t = 0, k = 0; k < s.videoTracks[0].clips.numItems; k++) { var c = s.videoTracks[0].clips[k]; if (Math.abs(c.start.seconds - t) > .001) out.push('  GAP before ' + c.name); t = c.end.seconds; }
}
return out.join('\n');
