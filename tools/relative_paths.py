"""Git clean filter: replaces the project's own folder in a .prproj by relative paths. stdin -> stdout, see README."""
import gzip, re, sys

data = sys.stdin.buffer.read(); packed = data[:2] == b"\x1f\x8b"; xml = gzip.decompress(data) if packed else data
roots = set()
for rel, full in re.findall(rb"<RelativePath>\.\\([^<]+)</RelativePath>\s*<FilePath>([^<]+)</FilePath>", xml):
    if full.endswith(b"\\" + rel) and len(full) > len(rel) + 2: roots.add(full[:-len(rel)])
for root in sorted(roots, key=len, reverse=True): xml = xml.replace(b"\\\\?\\" + root, b".\\").replace(root, b".\\")
sys.stdout.buffer.write(gzip.compress(xml, 9, mtime=0) if packed else xml)
