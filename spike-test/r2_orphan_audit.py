"""Read-only R2 orphan-object audit.

Credentials are read from R2__* environment variables and never printed.
The DB image-key set is supplied as a plain text file (one key per line),
typically exported with:

  docker exec sakura-postgres psql -U postgres -d sakurafilter -tAc \
    "SELECT image_key FROM product_images WHERE image_key IS NOT NULL
     UNION SELECT image_key FROM products WHERE image_key IS NOT NULL
     UNION SELECT image_key FROM catalog.oem_product_images WHERE image_key IS NOT NULL" \
    > db_keys.txt

Usage:
  R2__Endpoint=... R2__AccessKeyId=... R2__AccessKeySecret=... R2__BucketName=... \
    python spike-test/r2_orphan_audit.py --db-keys db_keys.txt --prefix products/
"""
import argparse
import datetime
import hashlib
import hmac
import os
import urllib.error
import urllib.parse
import urllib.request
import xml.etree.ElementTree as ET


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--db-keys', required=True)
    parser.add_argument('--prefix', default='products/')
    args = parser.parse_args()

    host = os.environ['R2__Endpoint'].strip()
    ak = os.environ['R2__AccessKeyId'].strip()
    sk = os.environ['R2__AccessKeySecret'].strip()
    bucket = os.environ['R2__BucketName'].strip()

    now = datetime.datetime.now(datetime.timezone.utc)
    amz = '{0:04d}{1:02d}{2:02d}T{3:02d}{4:02d}{5:02d}Z'.format(
        now.year, now.month, now.day, now.hour, now.minute, now.second)
    day = '{0:04d}{1:02d}{2:02d}'.format(now.year, now.month, now.day)

    params = {'list-type': '2', 'prefix': args.prefix, 'max-keys': '1000'}
    query = '&'.join(
        '{0}={1}'.format(urllib.parse.quote(k, safe=''), urllib.parse.quote(v, safe=''))
        for k, v in sorted(params.items()))
    canonical = '\n'.join([
        'GET', '/' + bucket + '/', query,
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

    def sign(key, msg):
        return hmac.new(key, msg.encode(), hashlib.sha256).digest()

    key = sign(('AWS4' + sk).encode(), day)
    key = sign(key, 'auto')
    key = sign(key, 's3')
    key = sign(key, 'aws4_request')
    signature = hmac.new(key, string_to_sign.encode(), hashlib.sha256).hexdigest()

    request = urllib.request.Request(
        'https://' + host + '/' + bucket + '/?' + query,
        headers={
            'Authorization': 'AWS4-HMAC-SHA256 Credential=' + ak + '/' + scope
                + ', SignedHeaders=host;x-amz-content-sha256;x-amz-date, Signature=' + signature,
            'x-amz-date': amz,
            'x-amz-content-sha256': 'UNSIGNED-PAYLOAD',
        })
    try:
        payload = urllib.request.urlopen(request, timeout=30).read()
    except urllib.error.HTTPError as exc:
        print('r2_list=FAILED status=' + str(exc.code))
        print(exc.read().decode('utf-8', 'replace')[:600])
        return 1

    root = ET.fromstring(payload)
    ns = {'s': 'http://s3.amazonaws.com/doc/2006-03-01/'}
    objects = [node.text for node in root.findall('s:Contents/s:Key', ns)]
    truncated = root.findtext('s:IsTruncated', namespaces=ns)
    print('r2_list=OK objects=' + str(len(objects)) + ' truncated=' + str(truncated))

    with open(args.db_keys, encoding='utf-8') as fh:
        db_keys = {line.strip() for line in fh if line.strip()}
    orphans = [obj for obj in objects if obj not in db_keys]
    print('db_keys=' + str(len(db_keys)) + ' orphan_objects=' + str(len(orphans)))
    for key in orphans:
        print('ORPHAN ' + key)
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
