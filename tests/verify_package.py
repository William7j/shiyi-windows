"""Read-only file checks for a published directory, including non-ASCII ZIP names."""
from pathlib import Path
import hashlib,json,sys,zipfile
from PIL import Image,ImageSequence

folder=Path(sys.argv[1]).resolve()
root=Path(__file__).resolve().parents[1]
version=json.loads((root/'package.json').read_text('utf-8'))['version']
label=f'拾义独立版-{version}'
product=folder/(label+'-win-x64')
code=label+'-源码'
def sha(b):return hashlib.sha256(b).hexdigest()
def manifest(basedir):
    return {p.relative_to(basedir).as_posix():sha(p.read_bytes()) for p in basedir.rglob('*') if p.is_file()}
def archive(name):
    with zipfile.ZipFile(folder/(name+'.zip')) as z:
        assert z.testzip() is None
        data={}
        for entry in z.infolist():
            if entry.is_dir():continue
            p=entry.filename.replace('\\','/')
            assert p.startswith(name+'/') and '..' not in p.split('/')
            rel=p[len(name)+1:]
            assert rel not in data
            data[rel]=sha(z.read(entry))
        return data
files=manifest(product)
assert files==archive(product.name)
assert '拾义.exe' in files and all(key not in files for key in ['preferences.json','reading.sqlite3','manifest.json'])
assert set(files).issuperset({'ui/guide.html','ui/options.html','ui/library.html','ui/practice.html','ui/panel.html','使用说明.md'})
source=archive(code)
for doc in ['LICENSE','NOTICE','KaTeX-fonts-LICENSE.txt','WebView2-NOTICE.txt','WebView2-LICENSE.txt','UIAutomation-LICENSE.txt']:
    src=doc if doc in ('LICENSE','NOTICE') else 'vendor/'+doc
    assert files[doc]==source[src],doc
assert files['LICENSE']=='cfc7749b96f63bd31c3c42b5c471bf756814053e847c10f3eb003417bc523d30'
for item in ('dompurify','katex','marked'):
    assert f'ui/lib/{item}-LICENSE.txt' in files
assert 'Apache License' in (folder/'拾义新手教程.html').read_text('utf8')
for path in list(files)+list(source):
    assert not path.startswith(('build/','node_modules/','验收日志/','.git/','WebView/'))
    assert Path(path).name not in ('.env','preferences.json','reading.sqlite3')
    assert Path(path).suffix not in ('.log','.pfx','.key','.db','.pyc')
for rel,digest in source.items():
    assert sha((root/rel).read_bytes())==digest,rel
assert set(source).issuperset({'README.md','tools/build.ps1','native/Desktop.cs','ui/panel.js','docs/验收记录.md','docs/拾义独立版-Windows产品计划.md'})
for line in (folder/(label+'-SHA256.txt')).read_text('utf8').splitlines():
    digest,name=line.split('  ',1)
    assert digest==sha((folder/name).read_bytes()),name
timeline=json.loads((product/'ui/guide/timing.json').read_text('utf8'))
assert len(timeline)==6
count=0
for name,delays in timeline.items():
    with Image.open(product/'ui/guide'/(name+'.gif')) as f:
        assert f.size==(760,442)
        assert f.n_frames==len(delays)
        assert [frame.info.get('duration') for frame in ImageSequence.Iterator(f)]==delays
        count+=len(delays)
if len(sys.argv)>2:
    other=Path(sys.argv[2]).resolve()
    check=manifest(other)
    assert files==check,[(rel,dig,check.get(rel)) for rel,dig in files.items() if check.get(rel)!=dig]
    print('Program is identical to the independently checked directory.')
print('PASS manifest, CRCs, source files, portable package and GIF timings',len(source),len(files),count)
