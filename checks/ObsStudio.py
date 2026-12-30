"""Exercise OBS Studio's standard Browser source in a disposable portable profile."""
import base64, ctypes, io, os, time, logging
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
source = 'Cat Cursor'
client.create_input(scene, source, 'browser_source',
                    dict(url=os.environ['PREVIEW'], width=1280, height=720, is_local_file=False), True)
Path('screens').mkdir(exist_ok=True)
desktop = ctypes.windll.user32
for name, position in [('left',.23), ('right',.79)]:
    desktop.SetCursorPos(int(desktop.GetSystemMetrics(0)*position), int(desktop.GetSystemMetrics(1)*.56))
    desktop.mouse_event(1, 1, 1, 0, 0)
    for attempt in range(20):
        time.sleep(.8)
        data = client.get_source_screenshot(source, "png", 1280, 720, -1).image_data
        pixels = base64.b64decode(data.partition(',')[2])
        alpha = Image.open(io.BytesIO(pixels)).convert('RGBA').getchannel("A")
        hist, box = alpha.histogram(), alpha.getbbox()
        Path('screens/obs-' + name + '.png').write_bytes(pixels)
        if box and hist[0] > 850000 and sum(hist[180:]) > 100 and abs((box[0]+box[2])/2560-position) < .15:
            print("PASS real OBS browser", name, box, "transparent pixels", hist[0], "pet pixels", sum(hist[180:]))
            break
    else:
        print("Last frame bounds, alpha counts",box,hist[0],hist[255])
        raise RuntimeError("Could not see the cat in OBS at the expected position")
client.disconnect()
