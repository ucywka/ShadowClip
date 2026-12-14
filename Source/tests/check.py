"""Offline verification: python check.py ffmpeg.exe path_to_video 312456321654 5"""
import array, math, sys, subprocess
ff, video, modes, seconds = sys.argv[1:]
seconds = int(seconds)
def data(stream, *args):
    return subprocess.check_output([ff, '-v', 'error', '-xerror', '-i', video, '-map', '0:'+stream, *args, '-'])
v = data('v:0', '-vf', 'scale=64:36,format=gray', '-fps_mode', 'passthrough', '-f', 'rawvideo')
a = array.array('h', data('a:0', '-ar', '48000', '-ac', '2', '-f', 's16le'))
print('frames', len(v)//2304, 'audio_seconds',len(a)/96000)
for i,m in enumerate(modes):
    # Exclude 0.4 seconds from each boundary for codec delay and source initialization.
    b = i*seconds*30 + 12
    e = (i+1)*seconds*30 - 12
    picture = v[b*2304:e*2304]
    samples = a[b*3200:e*3200]
    peak = max(map(abs,samples))
    level = round(20*math.log10(peak/32768),1) if peak else '-inf'
    print(i*seconds,m,'luma_max',max(picture),'audio_peak_dBFS',level)
    if m in '34': assert max(picture)<5
    if m in '356': assert peak<=2
    if m in '15': assert max(picture)>5
