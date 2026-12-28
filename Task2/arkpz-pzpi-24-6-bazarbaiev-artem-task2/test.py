"""Integration test against a local, disposable SmartScale database."""
import json
from urllib.request import Request, urlopen
from urllib.error import HTTPError
from uuid import uuid4

base = 'http://127.0.0.1:5182/api'
count = 0

def check(method, path, status, key=None, data=None):
    global count
    headers = {'Content-Type': 'application/json'}
    if key:
        headers['X-Key'] = key
    body = json.dumps(data).encode() if data is not None else None
    try:
        result = urlopen(Request(base + path, body, headers, method=method), timeout=10)
    except HTTPError as error:
        result = error
    raw = result.read()
    if result.code != status:
        raise RuntimeError(f'{path}: expected {status}, got {result.code} {raw[:200]}')
    count += 1
    print(f'{count:02}  {method:6} {path:95} {status}')
    return json.loads(raw) if raw else None

a = check('POST', '/accounts', 201, data={'name':'Anna'})
b = check('POST', '/accounts', 201, data={'name':'Max'})
scale = check('POST', '/scales', 201, a['key'], {'name':'Demo'})
prefix = '/scales/' + scale['id']
check('POST', prefix + '/sessions', 404, b['key'])
s = check('POST', prefix + '/sessions', 201, a['key'])
r = dict(id=str(uuid4()), weighingId=s['id'], kg=72.4, takenUtc=s['startedUtc'])
check('POST', '/readings', 401, a['key'], r)
check('POST', '/readings', 400, scale['key'], dict(r, kg=-1))
check('POST', '/readings', 201, scale['key'], r)
check('POST', '/readings', 200, scale['key'], r)
check('POST', '/readings', 409, scale['key'], dict(r, kg=73))
check('POST', '/readings', 409, scale['key'], dict(r, id=str(uuid4())))
check('PUT', prefix + '/members/' + b['id'], 204, a['key'])
check('POST', prefix + '/sessions', 201, b['key'])
assert check('GET', '/readings', 200, b['key']) == []
check('DELETE', '/readings/' + r['id'], 404, b['key'])
rows = check('GET', '/readings', 200, a['key'])
assert len(rows) == 1 and rows[0]['kg'] == 72.4 and rows[0]['id'] == r['id']
check('GET', '/readings?take=101', 400, a['key'])
check('DELETE', '/readings/' + r['id'], 204, a['key'])
assert check('GET', '/readings', 200, a['key']) == []
print('PASS', count)
