// Lists every clip of every sequence in the open project (tab separated), to see its current state.
var o = [app.project.path], n = app.project.sequences.numSequences;
for (var i = 0; i < n; i++) { var s = app.project.sequences[i];
    var kinds = [s.videoTracks, s.audioTracks];
    for (var a = 0; a < 2; a++) for (var k = 0; k < kinds[a].numTracks; k++) for (var j = 0, t = kinds[a][k]; j < t.clips.numItems; j++) { var c = t.clips[j]; o.push([s.name, 'VA'.charAt(a) + (k + 1), c.name, c.start.seconds.toFixed(3), c.end.seconds.toFixed(3), c.inPoint.seconds.toFixed(3)].join('\t')); } }
return o.join('\n');
