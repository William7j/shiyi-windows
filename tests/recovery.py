"""Interrupt isolated QA upgrade workers; restart the fixture and verify recovery."""
import os,sys,shutil,subprocess,tempfile,hashlib
from pathlib import Path
from types import SimpleNamespace
from update_suite import root_process,command,wait,ROOT,time,reg
def digest(root):
    return {f.relative_to(root):hashlib.sha256(f.read_bytes()).digest() for f in root.rglob('*') if f.is_file()}
def run(releases,setup):
    one,two=[releases/('qa-v'+str(n)) for n in (1,2)]
    assert all((p/'test-build.flag').is_file() for p in (one,two))
    base=Path(tempfile.mkdtemp(prefix='Shiyi-recovery-'))
    target=base/'portable'
    if setup:
        target=Path(os.environ['LOCALAPPDATA'])/'Programs/ShiyiQA'
        assert not target.exists() and not reg('InstallLocation')
        installer=base/'test.exe'
        shutil.copyfile(one/'shiyi-windows-1.2.0-x64.exe',installer)
        subprocess.run([str(installer),'/S'],cwd=base,check=True,timeout=75)
        assert Path(reg('InstallLocation'))==target
    else:shutil.copytree(next(one.glob('拾义独立版-*-win-x64')),target)
    exe=target/'拾义.exe'
    profile=base/'profile'
    identity=hashlib.sha256(str(target).upper().encode()).hexdigest()[:24].upper()
    cache=profile/'Updates'/(('setup-' if setup else 'zip-')+identity)
    cache.mkdir(parents=True)
    worker=cache/'Apply.exe'
    shutil.copyfile(target/'Shiyi.Update.exe',worker)
    shutil.copyfile(two/'shiyi-update.json',cache/'offer.json')
    package='shiyi-windows-1.2.1-x64.'+('exe' if setup else 'zip')
    shutil.copyfile(two/package,cache/package)
    before=digest(target)
    env={**os.environ,'SHIYI_PROFILE':str(profile)}
    for fault in ('backup','partial','beforeStart'):
        r=subprocess.run([str(worker),'apply','2147483646',str(target)],cwd=cache,env={**env,'SHIYI_TEST_FAILURE':fault},timeout=75)
        assert r.returncode==93 and (cache/'pending.txt').exists(),(fault,r.returncode)
        assert subprocess.run([str(exe)],cwd=target,env=env,timeout=15).returncode==0
        current=wait(lambda:root_process(exe),25,'recovered process')
        wait(lambda:not (cache/'pending.txt').exists())
        assert digest(target)==before
        if setup:assert reg('DisplayVersion')=='1.2.0' and Path(reg('InstallLocation'))==target
        time.sleep(1.4)
        command(SimpleNamespace(p=SimpleNamespace(pid=current)),'退出拾义')
        wait(lambda:not root_process(exe))
        time.sleep(1)
        print('PASS','setup' if setup else 'portable',fault,'interrupted upgrade recovered original file set',flush=True)
    if setup:
        subprocess.run([str(target/'Uninstall.exe'),'/S'],check=True,timeout=30)
        wait(lambda:not target.exists() and not reg('DisplayVersion'),16,'uninstall')
if __name__=='__main__':
    for setup in (False,True):run(ROOT/'build'/os.environ['SHIYI_QA_RELEASES'],setup)
