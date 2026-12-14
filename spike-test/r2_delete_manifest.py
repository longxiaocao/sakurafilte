"""Delete explicit R2 object keys from a manifest (one key per line).

Credentials are read from R2__* environment variables and never printed.
Only keys listed in the manifest are deleted; no prefix scan or wildcard.
"""
import datetime
import hashlib
import hmac
import os
import sys
import time
import urllib.error
import urllib.parse
import urllib.request


def sign_request(method, host, bucket, key, ak, sk, now):
    amz = '{0:04d}{1:02d}{2:02d}T{3:02d}{4:02d}{5:02d}Z'.format(
        now.year, now.month, now.day, now.hour, now.minute, now.second)
    day = '{0:04d}{1:02d}{2:02d}'.format(now.year, now.month, now.day)
    uri = '/' + bucket + '/' + urllib.parse.quote(key, safe='/')
    canonical = '\n'.join([
        method, uri, '',
        'host:' + host,
        'x-amz-content-sha256:UNSIGNED-PAYLOAD',
        'x-amz-date:' + amz,
        '',
        'host;x-amz-content-sha256;x-amz-date',
        'UNSIGNED-PAYLOAD',
    ])
    scope = day + '/auto/s3/aws4_request'
    string_to_sign = '\n'.join([
        'AWS4-HMAC-SHA256', amz, scope,
        hashlib.sha256(canonical.encode()).hexdigest(),
    ])

    def sign(k, msg):
        return hmac.new(k, msg.encode(), hashlib.sha256).digest()

    k = sign(('AWS4' + sk).encode(), day)
    k = sign(k, 'auto')
    k = sign(k, 's3')
    k = sign(k, 'aws4_request')
    signature = hmac.new(k, string_to_sign.encode(), hashlib.sha256).hexdigest()
    headers = {
        'Authorization': 'AWS4-HMAC-SHA256 Credential=' + ak + '/' + scope
            + ', SignedHeaders=host;x-amz-content-sha256;x-amz-date, Signature=' + signature,
        'x-amz-date': amz,
        'x-amz-content-sha256': 'UNSIGNED-PAYLOAD',
    }
    return 'https://' + host + uri, headers


def main():
    manifest = sys.argv[1]
    host = os.environ['R2__Endpoint'].strip()
    ak = os.environ['R2__AccessKeyId'].strip()
    sk = os.environ['R2__AccessKeySecret'].strip()
    bucket = os.environ['R2__BucketName'].strip()
    with open(manifest, encoding='utf-8') as fh:
        keys = [line.strip() for line in fh if line.strip()]
    print('manifest_keys=' + str(len(keys)))
    ok = 0
    failed = 0
    for idx, key in enumerate(keys, 1):
        if not key.startswith('products/'):
            print('SKIP unexpected-key ' + key)
            failed += 1
            continue
        url, headers = sign_request('DELETE', host, bucket, key,
                                    ak, sk, datetime.datetime.now(datetime.timezone.utc))
        req = urllib.request.Request(url, headers=headers, method='DELETE')
        try:
            with urllib.request.urlopen(req, timeout=30) as resp:
                status = resp.status
            if status in (200, 204):
                ok += 1
            else:
                failed += 1
                print('DELETE_FAIL ' + str(status) + ' ' + key)
        except urllib.error.HTTPError as exc:
            failed += 1
            print('DELETE_FAIL ' + str(exc.code) + ' ' + key + ' ' + exc.read().decode('utf-8', 'replace')[:120])
        except Exception as exc:  # noqa: BLE001
            failed += 1
            print('DELETE_ERR ' + key + ' ' + str(exc)[:120])
        if idx % 20 == 0:
            time.sleep(0.5)
    print('deleted=' + str(ok) + ' failed=' + str(failed))
    return 0 if failed == 0 else 1


if __name__ == '__main__':
    raise SystemExit(main())
