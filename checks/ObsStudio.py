"""Exercise OBS Studio's standard Browser source in a disposable portable profile."""
import base64, io, os, time, logging
from pathlib import Path
from PIL import Image
import obsws_python as obs

logging.disable(logging.CRITICAL)
for _ in range(40):
    try:
        client = obs.ReqClient(host="127.0.0.1", port=4455, password=os.environ["OBS_TEST_PASSWORD"], timeout=4)
        break
    except Exception:
        time.sleep(1)
else:
    raise RuntimeError("Portable OBS did not start its test interface")
print("OBS Studio", client.get_version().obs_version)
scene = client.get_current_program_scene().current_program_scene_name
print("Using standard Browser source", "browser_source" in client.get_input_kind_list().input_kinds)
source = 'Cat Cursor'
client.create_input(scene, source, 'browser_source',
                    dict(url=os.environ['PREVIEW'], width=1280, height=720, is_local_file=False), True)
Path('screens').mkdir(exist_ok=True)
for attempt in range(24):
    time.sleep(.7)
    data = client.get_source_screenshot(source, "png", 1280, 720, -1).image_data
    pixels = base64.b64decode(data.partition(',')[2])
    img = Image.open(io.BytesIO(pixels)).convert('RGBA')
    hist = img.getchannel('A').histogram()
    if hist[0] > 850000 and sum(hist[180:]) > 100:
        Path('screens/obs-studio.png').write_bytes(pixels)
        print("PASS real OBS browser, transparent pixels", hist[0], "pet pixels", sum(hist[180:]))
        break
else:
    print("Last frame alpha counts",hist[0],hist[255])
    raise RuntimeError("Could not see the cat in OBS")
client.disconnect()
