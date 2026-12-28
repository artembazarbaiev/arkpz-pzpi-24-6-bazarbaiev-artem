"""Run after dotnet build, with two distinct, empty lab databases."""
import os, json, subprocess, sys, time, tempfile
from pathlib import Path
from datetime import date, datetime, timezone, timedelta
from urllib.request import Request, urlopen
from urllib.error import HTTPError

dll = ['dotnet', 'bin/Debug/net8.0/SmartScale.dll']
url = 'http://127.0.0.1:5182'
admin = os.environ['ScaleAdminKey']
other = os.environ['ScaleRestoreConnection']
assert other != os.environ['ConnectionStrings__Scale']
count = 0

def run(*args, fail=None):
    p = subprocess.run(dll + list(args), capture_output=True, encoding='utf-8', errors='replace')
    if fail:
        if p.returncode == 0 or fail not in p.stderr:
            raise RuntimeError('Expected rejection: ' + fail + p.stderr[-500:])
        print('Rejected:', fail)
    elif p.returncode:
        raise RuntimeError(p.stderr[-1200:])
    return p.stdout

def start():
    proc = subprocess.Popen(dll + ['--urls',url], stdout=subprocess.DEVNULL)
    for i in range(60):
        if proc.poll() is not None:
            raise RuntimeError('Server stopped')
        try:
            schema = urlopen(url+'/swagger/v1/swagger.json',timeout=2).read()
            Path('openapi.json').write_bytes(schema)
            return proc
        except OSError:
            time.sleep(.25)
    proc.terminate()
    raise TimeoutError('No Swagger endpoint')

def request(path, status=200, method='GET', value=None, key=None):
    global count
    headers = {'Content-Type':'application/json'}
    headers['X-Admin' if path.startswith('/admin') else 'X-Key'] = admin if key is None else key
    body = json.dumps(value).encode() if value is not None else None
    try:
        response = urlopen(Request(url+'/api'+path, body, headers, method=method),timeout=10)
    except HTTPError as e:
        response = e
    raw = response.read()
    assert response.code == status, (path, response.code, raw[:200])
    count += 1
    print(count, method, path, status)
    return json.loads(raw) if raw else None

analysis = '/analysis?heightM=1.8&targetKg=71'
demo = run('demo').split('DEMO_KEY=')[-1].strip()
proc = start()
try:
    subprocess.run([sys.executable,'test.py'],check=True)
    stats = request(analysis,key=demo)
    assert len(stats['days']) == 8 and stats['days'][-1]['mass'] == 72
    assert (stats['mean'],stats['bmi'],stats['changePerDay']) == (72.7,22.22,-0.1)
    assert stats['forecast'] == str(datetime.now(timezone.utc).date()+timedelta(days=10))
    print('Median 72 | Mean 72.7 | BMI 22.22 | slope -0.1 | forecast +10 d')
    pounds = request(analysis+'&unit=lb&lang=en',key=demo)
    assert abs(pounds['mean']-160.276)<0.01 and pounds['bmi'] == stats['bmi']
    assert request('/analysis?targetKg=75',key=demo)['forecast'] is None
    request('/analysis?zone=invalid-zone',400,key=demo)
    request('/analysis?heightM=0',400,key=demo)
    request('/admin/accounts',401,key=demo)
    users = request('/admin/accounts')
    assert all('keyHash' not in u for u in users)
    uid = next(u['id'] for u in users if u['name']=='Demo')
    route = '/admin/accounts/'+uid+'?blocked='
    request(route+'true',204,'PUT')
    request(analysis,401,key=demo)
    request(route+'false',204,'PUT')
    assert request('/admin/scales')
    # Register a separate scale so its device key is available to this client.
    new = request('/scales',201,'POST',{'name':'Isolated'},demo)
    route = '/admin/scales/'+new['id']+'?disabled='
    request(route+'true',204,'PUT')
    request('/scales/'+new['id']+'/sessions',404,'POST',key=demo)
    request(route+'false',204,'PUT')
    request('/scales/'+new['id']+'/sessions',201,'POST',key=demo)
    old = request('/admin/settings')
    request('/admin/settings',400,'PUT',{'minDays':1,'horizon':10})
    request('/admin/settings',200,'PUT',{'minDays':9,'horizon':30})
    assert request(analysis,key=demo)['forecast'] is None
    request('/admin/settings',200,'PUT',{'minDays':7,'horizon':5})
    assert request(analysis,key=demo)['forecast'] is None
    request('/admin/settings',200,'PUT',old)
    assert len(request('/admin/events')) >= 7
    request('/admin/certificate',204)
finally:
    proc.terminate()
    proc.wait()

with tempfile.TemporaryDirectory() as folder:
    file = str(Path(folder)/'archive.ssb')
    run('backup',file)
    run('restore',file,fail='Restore requires an empty database')
    os.environ['ConnectionStrings__Scale'] = other
    run('restore',file)
    proc = start()
    try:
        assert request(analysis,key=demo) == stats
        assert request('/admin/settings') == old
        assert request('/admin/events')[0]['action'] == 'restore'
    finally:
        proc.terminate()
        proc.wait()
print('PASS: 19 baseline +',count,'additional HTTP requests; backup/restore OK')
