"""py -X utf8 scripts/icons/iconfont.py <repo> <repo>/src/CogniCustos.Ui/Assets/Fonts [folder with the four files]: the icons the interface uses, from Microsoft's Fluent UI System Icons (MIT), under the codes the pages already have.
Reads the codes from the source; a code with no name here stops the build. Two fonts: CcIcons (regular) and CcIconsFilled (the chosen page).
To add an icon: use its code in a page, write the code and the Fluent name into MAP, run this again. It needs fontTools and four files that
are not kept here (7 MB): FluentSystemIcons-Regular and -Filled, .ttf and .json, from the fonts folder of github.com/microsoft/fluentui-system-icons."""
import sys,os,re,json
from fontTools.ttLib import TTFont
from fontTools import subset
repo,out=sys.argv[1:3]; H=sys.argv[3] if len(sys.argv)>3 else os.path.dirname(os.path.abspath(__file__))
MAP={'E700':'navigation','E707':'location','E70B':'note','E70D':'chevron_down','E70E':'chevron_up','E70F':'edit','E710':'add','E711':'dismiss','E712':'more_horizontal','E713':'settings',
'E715':'mail','E718':'pin','E71A':'stop','E71B':'link','E71F':'zoom_out','E720':'mic','E721':'search','E723':'attach','E724':'send','E72B':'arrow_left','E72E':'lock_closed','E734':'star','E735':'star','E736':'book_open',
'E73A':'checkbox_checked','E73E':'checkmark','E74D':'delete','E753':'cloud','E767':'speaker_2','E76B':'chevron_left','E76C':'chevron_right','E774':'globe','E77B':'person','E787':'calendar_ltr',
'E7B3':'eye','E7BA':'warning','E7C1':'flag','E7ED':'alert','E80F':'home','E81C':'history','E823':'clock','E82D':'book','E896':'arrow_download','E897':'question','E89F':'panel_right_contract','E8A3':'zoom_in',
'E8A5':'document','E8AC':'rename','E8A7':'open','E8B7':'folder','E8B9':'image','E8BD':'chat','E8C0':'calendar_add','E8E5':'folder_open','E8F1':'library','E8F4':'task_list_ltr','E8FD':'text_bullet_list_ltr','E91B':'image',
'E921':'subtract','E923':'square_multiple','E930':'checkmark_circle','E9D5':'task_list_ltr','EA3A':'circle','EA8F':'alert'}
used=set()
for top in ('src/CogniCustos.Ui','samples/CogniCustos.Sample'):
    for d,_,fs in os.walk(os.path.join(repo,top)):
        if os.sep+'obj' in d or os.sep+'bin' in d: continue
        for f in fs:
            if f.endswith(('.axaml','.cs')) and f!='MathText.cs': used|={m.upper() for m in re.findall(r'(?:&#x|\\u)([Ee][0-9A-Fa-f]{3});?',open(os.path.join(d,f),encoding='utf-8-sig').read())}
lost=sorted(used-MAP.keys()); print(len(used),'codes used; no name for',lost)
for style,family in (('Regular','CcIcons'),('Filled','CcIconsFilled')):
    names=json.load(open(f'{H}/FluentSystemIcons-{style}.json')); font=TTFont(f'{H}/FluentSystemIcons-{style}.ttf'); cmap=font.getBestCmap(); new={}; gone=[]
    for code in sorted(used&MAP.keys()):
        for size in (20,24,16,28,32,12):
            k=f'ic_fluent_{MAP[code]}_{size}_{style.lower()}'
            if k in names and names[k] in cmap: new[int(code,16)]=cmap[names[k]]; break
        else: gone.append((code,MAP[code]))
    if gone: print(style,'not in the set:',gone)
    for t in font['cmap'].tables: t.cmap=dict(new) if t.isUnicode() else {}
    font['cmap'].tables=[t for t in font['cmap'].tables if t.isUnicode() and t.format==4] or font['cmap'].tables[:1]
    o=subset.Options(); o.layout_features=[]; o.name_IDs=['*']; o.notdef_outline=True; s=subset.Subsetter(o); s.populate(unicodes=new); s.subset(font)
    # Fluent leaves a wider empty edge than Windows' font: drawn 1.16 times as large around the middle, so no page changes its look
    em=font['head'].unitsPerEm; big=1.16; glyf=font['glyf']
    for g in font.getGlyphOrder():
        shape=glyf[g]
        if shape.isComposite(): raise SystemExit('composite '+g)
        if shape.numberOfContours>0:
            shape.coordinates.translate((-em/2,-em/2)); shape.coordinates.scale((big,big)); shape.coordinates.translate((em/2,em/2)); shape.coordinates.toInt(); shape.recalcBounds(glyf)
            w,_=font['hmtx'][g]; font['hmtx'][g]=(w,shape.xMin)
            if shape.xMin<-em*.03 or shape.xMax>em*1.03 or shape.yMin<-em*.03 or shape.yMax>em*1.03: print('  wider than its box:',g,shape.xMin,shape.xMax,shape.yMin,shape.yMax)
    for r in font['name'].names:
        if r.nameID in (1,3,4,6,16): r.string=family
    os.makedirs(out,exist_ok=True); p=f'{out}/{family}.ttf'; font.save(p); h=font['hhea']; print(p,os.path.getsize(p),'bytes',len(new),'icons; em',font['head'].unitsPerEm,'ascent',h.ascent,'descent',h.descent)
if lost: sys.exit(1)
