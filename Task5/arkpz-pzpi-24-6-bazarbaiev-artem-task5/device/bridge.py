"""Private, local bridge for the Lab 3 HTTP API. No keys go into Wokwi."""
import json
import math
import subprocess
import sys
import uuid
from datetime import datetime
from urllib.request import Request, urlopen
from urllib.error import HTTPError, URLError

URL = 'http://127.0.0.1:5182/api'

def call(path, body=None, key=None, expected=200):
    headers = {'Content-Type':'application/json'}
    if key:
        headers['X-Key'] = key
    data = None if body is None else json.dumps(body).encode()
    with urlopen(Request(URL + path, data=data, headers=headers), timeout=10) as r:
        if r.status not in (expected if isinstance(expected, tuple) else (expected,)):
            raise RuntimeError(f'{path}: expected {expected}, received {r.status}')
        print(path, r.status)
        return json.load(r)

def main():
    profile = call('/accounts', {'name':'Lab4'}, expected=201)
    scale = call('/scales', {'name':'Dual HX711'}, profile['key'], 201)
    session = call('/scales/'+scale['id']+'/sessions', {}, profile['key'], 201)
    epoch = math.ceil(datetime.fromisoformat(session['startedUtc'].replace('Z','+00:00')).timestamp())
    rid = str(uuid.uuid4())
    params = [session['id'], rid, str(epoch)]
    if len(sys.argv) == 2:
        output = subprocess.check_output([sys.argv[1]] + params, text=True)
        print(output, end='')
        line = next(s for s in output.splitlines() if s.startswith('{'))
    else:
        print('Copy this line to the Wokwi Serial Monitor:')
        print('ARM', *params)
        print('Set the load, wait for Stable, press SAVE.')
        line = input('Paste the complete JSON line here: ').strip()
    body = json.loads(line)
    if body['weighingId'] != session['id'] or body['id'] != rid:
        raise ValueError('This reading belongs to a different ARM command.')
    while True:
        try:
            result = call('/readings', body, scale['key'], (201, 200))
            break
        except HTTPError as error:
            if error.code < 500 or len(sys.argv) == 2:
                raise
            input('Server error. Restore service, then press Enter to retry.')
        except (URLError, TimeoutError, RuntimeError) as error:
            print('Possibly lost response:', error)
            if len(sys.argv) == 2 or input('Retry the SAME record? [y/N] ').lower() != 'y':
                raise
    repeated = call('/readings', body, scale['key'], 200)
    rows = call('/readings', key=profile['key'])
    if len(rows) != 1 or result != repeated or rows[0]['id'] != rid or rows[0]['kg'] != body['kg']:
        raise RuntimeError('Read-back failed')
    print('Verified: 1 record, kg =', rows[0]['kg'])
    print('Copy this confirmation to the Serial Monitor:')
    print('ACK', rid, 200)

if __name__ == '__main__':
    main()
