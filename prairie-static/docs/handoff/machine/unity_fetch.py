import json, subprocess, urllib.request, concurrent.futures as cf, os, sys, time
REPO='unityci/editor'
def tok():
    return json.load(urllib.request.urlopen(f'https://auth.docker.io/token?service=registry.docker.io&scope=repository:{REPO}:pull',timeout=30))['token']
T=tok()
man=json.loads(subprocess.check_output(['curl','-sS','-L','-H',f'Authorization: Bearer {T}','-H','Accept: application/vnd.oci.image.manifest.v1+json',f'https://registry-1.docker.io/v2/{REPO}/manifests/sha256:7ae20d87dedbf5fe3524972c38574a9240bd7e64d36fc4d49ce15ce0a099ac9e']))
L=max(man['layers'],key=lambda l:l['size']); dig,size=L['digest'],L['size']; print(L['mediaType'],dig,size,flush=True)
open('/opt/unity-image/manifest.json','w').write(json.dumps(man))
out='/opt/unity-image/layer/big.bin'
with open(out,'wb') as f: f.truncate(size)
CH=256*1024*1024
parts=[(o,min(o+CH,size)-1) for o in range(0,size,CH)]
def get(p):
    a,b=p
    for i in range(6):
        try:
            t=tok()
            r=subprocess.run(['curl','-sS','-L','--fail','-r',f'{a}-{b}','-H',f'Authorization: Bearer {t}',f'https://registry-1.docker.io/v2/{REPO}/blobs/{dig}','-o',f'/opt/unity-image/layer/p{a}'],capture_output=True,text=True)
            if r.returncode==0 and os.path.getsize(f'/opt/unity-image/layer/p{a}')==b-a+1:
                fd=os.open(out,os.O_WRONLY)
                with open(f'/opt/unity-image/layer/p{a}','rb') as s:
                    off=a
                    while True:
                        d=s.read(8<<20)
                        if not d: break
                        os.pwrite(fd,d,off); off+=len(d)
                os.close(fd); os.remove(f'/opt/unity-image/layer/p{a}'); print('ok',a//CH,'/',len(parts),flush=True); return
            print('retry',a,r.stderr[-200:],flush=True)
        except Exception as e: print('exc',e,flush=True)
        time.sleep(3*(i+1))
    raise SystemExit('failed '+str(a))
with cf.ThreadPoolExecutor(5) as ex: list(ex.map(get,parts))
h=subprocess.check_output(['sha256sum',out]).split()[0].decode(); print('sha256',h, 'MATCH' if 'sha256:'+h==dig else 'MISMATCH',flush=True)
