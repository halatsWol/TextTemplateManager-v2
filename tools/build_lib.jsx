// Helpers for build.mjs: fills the open project from tools\timeline.json, one sequence per call.
$.global.TTM = (function () {
    var PRESET = 'C:\\Program Files\\Adobe\\Adobe Premiere Pro 2023\\Settings\\SequencePresets\\Digital SLR\\1080p\\DSLR 1080p30.sqpreset';
    var items = {}, bins = {};
    app.enableQE();
    function sec(v) { var t = new Time(); t.seconds = Math.round(v * 30) / 30; return t; }
    function bin(name) {
        if (bins[name]) return bins[name];
        var r = app.project.rootItem;
        for (var i = 0; i < r.children.numItems; i++) if (r.children[i].name === name && r.children[i].type === 2) return bins[name] = r.children[i];
        return bins[name] = r.createBin(name);
    }
    function property(clip, component, name) {
        for (var c = 0; c < clip.components.numItems; c++)
            if (clip.components[c].displayName === component)
                for (var p = 0; p < clip.components[c].properties.numItems; p++)
                    if (clip.components[c].properties[p].displayName === name) return clip.components[c].properties[p];
        throw new Error('no ' + component + '/' + name + ' on ' + clip.name);
    }
    function animate(clip, prop, keys) {
        var same = true, i;
        for (i = 1; i < keys.length; i++) if (String(keys[i][1]) !== String(keys[0][1])) same = false;
        if (same) { prop.setValue(keys[0][1], true); return; }
        prop.setTimeVarying(true);
        for (i = 0; i < keys.length; i++) {
            var t = new Time();
            t.seconds = clip.inPoint.seconds + sec(keys[i][0]).seconds - clip.start.seconds;
            prop.addKey(t);
            prop.setValueAtKey(t, keys[i][1], false);
            prop.setInterpolationTypeAtKey(t, 5, false);
        }
    }
    return {
        load: function (paths, binName, prefix) {
            var b = bin(binName);
            app.project.importFiles(paths, true, b, false);
            for (var i = 0; i < b.children.numItems; i++) items[prefix + b.children[i].name] = b.children[i];
            return b.children.numItems + ' in ' + binName;
        },
        sequence: function (q) {
            qe.project.newSequence(q.name, PRESET);
            var s = app.project.activeSequence, g = s.getSettings(), i, k, rate = new Time();
            rate.ticks = '8467200000'; g.videoFrameRate = rate; s.setSettings(g);
            while (s.videoTracks.numTracks < q.tracks.length) qe.project.getActiveSequence().addTracks(1, s.videoTracks.numTracks, 0);
            for (i = 0; i < q.tracks.length; i++) try { s.videoTracks[i].name = q.tracks[i]; } catch (e) {}
            for (i = 0; i < q.clips.length; i++) {
                var c = q.clips[i], item = items[c.item];
                if (!item) throw new Error('missing ' + c.item);
                var track = c.audio ? s.audioTracks[c.track] : s.videoTracks[c.track], at = sec(c.start).seconds, clip = null;
                track.overwriteClip(item, at);
                for (k = track.clips.numItems - 1; k >= 0 && !clip; k--) if (Math.abs(track.clips[k].start.seconds - at) < .01) clip = track.clips[k];
                if (!clip) throw new Error('not placed: ' + c.item + ' at ' + at);
                if (c.end) clip.end = sec(c.end);
                if (c.position) animate(clip, property(clip, 'Motion', 'Position'), c.position);
                if (c.scale) animate(clip, property(clip, 'Motion', 'Scale'), c.scale);
                if (c.opacity) animate(clip, property(clip, 'Opacity', 'Opacity'), c.opacity);
            }
            var wrong = [];
            for (i = 0; i < q.clips.length; i++) {
                c = q.clips[i]; track = c.audio ? s.audioTracks[c.track] : s.videoTracks[c.track]; clip = null;
                for (k = 0; k < track.clips.numItems; k++) if (Math.abs(track.clips[k].start.seconds - sec(c.start).seconds) < .01) clip = track.clips[k];
                if (!clip || c.end && Math.abs(clip.end.seconds - sec(c.end).seconds) > .01) wrong.push(c.item + ' at ' + c.start.toFixed(2));
            }
            if (wrong.length) return 'WRONG in ' + q.name + ': ' + wrong.join(', ');
            s.projectItem.moveBin(bin(q.bin));
            items['sequence/' + q.name] = s.projectItem;
            return q.name + ': ' + q.clips.length + ' clips, ' + s.videoTracks.numTracks + ' video tracks, ' + (s.end / 254016000000).toFixed(2) + ' s (planned ' + q.length.toFixed(2) + ')';
        }
    };
})();
return 'ready';
