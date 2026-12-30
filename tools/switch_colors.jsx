var SCHEME = 'amber';   // slate or amber
// Points every graphic of the open project to graphics\<SCHEME>; positions, timing and keyframes stay.
var count = 0;
function walk(b) {
    for (var i = 0; i < b.children.numItems; i++) {
        var c = b.children[i];
        if (c.type === 2) { walk(c); continue; }
        if (c.isSequence()) continue;
        var p = c.getMediaPath(), n = p.replace(/\\graphics\\[^\\]+\\/, '\\graphics\\' + SCHEME + '\\');
        if (n === p) continue;
        c.changeMediaPath(n, true);
        if (c.getMediaPath() === n) count++;
    }
}
walk(app.project.rootItem);
return count + ' graphics now ' + SCHEME;
