"""Design 47, 3-6: writes src/CogniCustos.Core/Data/han-sounds.txt, one line per syllable (no tone) and the characters read so.

  py -I -X utf8 scripts/make-sound-table.py

The characters are those of GB 2312. The reading of each comes from the "Han-Latin" transform of the ICU library that is
part of Windows (icu.dll); its data are made by the Unicode Consortium (Unihan, CLDR) under the Unicode License V3, whose
notice is in docs/release/licences/unicode-license-v3.txt. One reading per character, the most common one.
"""
import ctypes, unicodedata
from pathlib import Path

P, I, U = ctypes.c_void_p, ctypes.c_int32, ctypes.c_wchar_p
icu = ctypes.WinDLL('icu.dll')
version = (ctypes.c_uint8 * 4)(); icu.u_getVersion(version)
icu.utrans_openU.restype = P
icu.utrans_openU.argtypes = [U, I, ctypes.c_int, P, I, P, P]
icu.utrans_transUChars.argtypes = [P, U, P, I, I, P, P]
error = ctypes.c_int(0)
transform = icu.utrans_openU('Han-Latin', -1, 0, None, 0, None, ctypes.byref(error))
if error.value > 0: raise SystemExit(f'ICU error {error.value}')

def sound(c):
    text = ctypes.create_unicode_buffer(c, 32); length = I(1); limit = I(1); e = ctypes.c_int(0)
    icu.utrans_transUChars(transform, text, ctypes.byref(length), 32, 0, ctypes.byref(limit), ctypes.byref(e))
    plain = ''.join(x for x in unicodedata.normalize('NFD', text.value.strip()) if x not in '\u0300\u0301\u0304\u030c')
    return unicodedata.normalize('NFC', plain)

table = {}
for high in range(0xB0, 0xF8):
    for low in range(0xA1, 0xFF):
        try: c = bytes([high, low]).decode('gb2312')
        except UnicodeDecodeError: continue
        s = sound(c)
        if s and s != c and s.replace('ü', 'u').isascii() and s.isalpha(): table.setdefault(s, []).append(c)
out = Path(__file__).parent.parent / 'src/CogniCustos.Core/Data/han-sounds.txt'
out.write_bytes(''.join(f'{s} {"".join(cs)}\r\n' for s, cs in sorted(table.items())).encode('utf-8'))
print('ICU', '.'.join(map(str, version)), len(table), 'syllables', sum(map(len, table.values())), 'characters', out.stat().st_size, 'bytes')
