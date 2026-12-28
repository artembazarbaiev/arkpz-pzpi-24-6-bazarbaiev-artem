"""Contract checks for a locally running SmartScale demo. Each run creates a fresh test profile."""
import json
from urllib.request import Request,urlopen
from urllib.error import HTTPError

def call(path, key='', data=None, code=200):
    body = None if data is None else json.dumps(data).encode()
    req = Request('http://127.0.0.1:5182/api/'+path,body,
                  {'Content-Type':'application/json','X-Key':key})
    try:
        r = urlopen(req, timeout=12)
    except HTTPError as e:
        r = e
    print(req.get_method(),path,r.status)
    if r.status != code:
        raise RuntimeError(f'Expected {code}, got {r.status}')
    return json.load(r) if code < 400 else None

assert call('health') == 'ready'
p = call('lab/profile',data={})
key,device = p['key'],p['device']
stats = call('analysis?targetKg=71&heightM=1.8',key)
assert stats['mean']==72.7 and stats['bmi']==22.22 and stats['changePerDay']==-0.1
s = call('scales/'+p['scaleId']+'/sessions',key,{},201)
params = dict(a=36,b=36,delta=0.3,limit=0.2,lb=True,session=s['id'])
call('lab/sample',key,params,401)
assert call('lab/sample',device,params)['state']=='motion'
r = call('lab/sample',device,dict(params,delta=0))
assert r['display']==158.73 and r['body']['kg']==72
call('readings',device,r['body'],201)
call('readings',device,r['body'],200)
call('readings',device,dict(r['body'],kg=74),409)
rows = call('readings',key)
assert len(rows)==10 and sum(row['id']==r['body']['id'] for row in rows)==1
print('PASS: C++ scale -> HTTP -> PostgreSQL -> history; no duplicate')
