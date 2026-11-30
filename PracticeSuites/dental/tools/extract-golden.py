# Reads the dental templates' cached values into Tests/Olympus_2.Tests/Fixtures/practice-dental-golden.json.
# Usage: python3 extract-golden.py <Olympus2_DataResources folder> <output json>
import openpyxl,warnings,json,sys,copy,os
warnings.filterwarnings('ignore')
DATA=sys.argv[1]; OUT=sys.argv[2]
DENTAL=os.path.join(DATA,'ReportTemplates','Report Templates','X-Ray','Dental')
def load(f): return openpyxl.load_workbook(f,data_only=True)
def num(ws,c):
    x=ws[c].value; return x if isinstance(x,(int,float)) and not isinstance(x,bool) else None
def status(ws,c):
    x=ws[c].value; return x if x in ('Pass','Fail','N/A') else None

def case(f, shift, rows, make, model, cid, unit, timer=True, lin_rows=None, overrides=None, lin=('BA4','BA5')):
    wb=load(f); de=wb['Data Entry']; kt=wb['kVp and Timer']; li=wb['Linearity']; su=wb['Summary']
    r=lambda n:n-shift
    st=[('I','M'),('R','Z'),('AJ','AN'),('AS','AW')]
    kvset=[num(de,f'{k}{r(34)}') for k,_ in st]
    msset=[num(de,f'{m}{r(34)}') for _,m in st]
    hv=[num(de,f'{k}{r(35)}') for k,_ in st]
    kv_m=[[(num(de,f'{k}{r(37)+i}') if k=='R' else (num(de,f'{k}{r(37)}') if i==0 else None)) for k,_ in st] for i in range(4)]
    ms_m=[[(num(de,f'{m}{r(37)+i}') if m=='Z' else (num(de,f'{m}{r(37)}') if i==0 else None)) for _,m in st] for i in range(4)]
    mr=[num(de,f'V{r(37)+i}') for i in range(4)]
    T={}
    T['technique.kvp.set']=kvset
    for i in range(4): T[f'technique.kvp.m{i+1}']=kv_m[i]
    rev=lambda l:list(reversed(l))
    if timer:
        T['technique.time.set']=rev(msset)
        for i in range(4): T[f'technique.time.m{i+1}']=rev(ms_m[i])
    else:
        for i in range(4): T[f'technique.time.m{i+1}']=[None,None,ms_m[i][1],None]
    T['technique.hvl.kvp']=kvset
    T['technique.hvl.hvl']=hv
    T['technique.repro.mr']=mr
    cells={'technique.mas':num(de,f'R{r(32)}'),'linearity.kvp':num(de,'J51' if shift==0 else 'J50')}
    lrows=lin_rows or ([55,56,57,58,59]+[64,65,66,67,68] if shift==0 else [54,55,56,57,58])
    mas=[num(de,f'B{x}') for x in lrows]; lmr=[num(de,f'G{x}') for x in lrows]
    if shift!=0:   # the V1 template has five large focal spot rows and no small focal spot rows
        mas=mas+[None]*5; lmr=lmr+[None]*5
    # rows without a reading are unused
    mas=[m if g is not None else None for m,g in zip(mas,lmr)]
    T['linearity.steps.mas']=mas; T['linearity.steps.mr']=lmr
    if overrides: T.update(overrides)
    exp={}
    kerr=[num(kt,f'AE{x}') for x in rows['kv'] if num(kt,f'AE{x}') is not None]
    exp['kvpAccuracy']={'value':round(max(abs(e) for e in kerr)*100,4),'status':status(su,rows['sum'][1])}
    exp['kvpRepro']={'value':round(num(kt,f"AJ{rows['kvrepro']}")*100,4),'status':status(su,rows['sum'][0])}
    exp['timerRepro']={'value':round(num(kt,f"AJ{rows['trepro']}")*100,4),'status':status(su,rows['sum'][2])}
    if timer:
        terr=[num(kt,f'AE{x}') for x in rows['t'] if num(kt,f'AE{x}') is not None]
        exp['timerAccuracy']={'value':round(max(abs(e) for e in terr)*100,4),'status':status(su,rows['sum'][3])}
    else: exp['timerAccuracy']={'status':'N/A'}
    marg=[num(kt,f'F{x}')-num(kt,f'R{x}') for x in rows['h'] if num(kt,f'F{x}') is not None]
    exp['hvl']={'value':round(min(marg),4),'status':status(su,rows['sum'][5])}
    bmax=num(li,lin[0]); bmin=num(li,lin[1]); avg=num(li,'G13')
    exp['linearity']={'value':round(max(bmax/avg-1,1-bmin/avg)*100,3),'status':status(su,rows['sum'][6])}
    exp['exposureRepro']={'value':round(num(li,'P40')*100,4),'status':status(su,rows['sum'][7])}
    return {'case':cid,'make':make,'model':model,'unit':unit,'cells':cells,'tables':T,'expected':exp}

# Summary rows: 17 kvpRepro, 18 kvpAccuracy, 19 timerRepro, 20 timerAccuracy, 21 kvp-vs, 22 hvl, 23 linearity, 24 variability, 25 repro
rows_dex={'kv':[5,6,7,8],'kvrepro':6,'t':[22,23,24,25],'trepro':24,'h':[48,49,50,51],'sum':['U17','U18','U19','U20',None,'U22','U23','U24','U25']}
rows_mid=dict(rows_dex)
rows_kavo={'kv':[5,6,8,9],'kvrepro':6,'t':[23,24,25,26],'trepro':25,'h':[49,50,51,52],'sum':rows_dex['sum']}
yes={'selectableTimer':'Yes','selectableMas':'Yes'}
cases=[]
cases.append(case(os.path.join(DENTAL,'Previous Versions','Dental V1 June 2025.xltm'),1,rows_dex,'Dexcowin','Cocoon DX-7017','dental-dex-2025',yes))
cases.append(case(os.path.join(DENTAL,'Dental KaVo V1 Aug 2026.xltm'),0,rows_kavo,'KaVo','NOMAD Pro2','dental-kavo-sample',yes))
cases.append(case(os.path.join(DENTAL,'Dental MidmarkProgeny V1 Aug 2026.xltm'),0,rows_mid,'Progeny','Preva Mobile','dental-midmark-sample',yes,lin=('AX4','AX5')))

# ---- the 2026 completed report (Kavu Nomad Pro), typed cell by cell from its Data Entry sheet
n26={'case':'dental-nomad-2026','make':'KaVo','model':'NOMAD Pro','unit':{'selectableTimer':'No','selectableMas':'Yes'},
 'cells':{'technique.mas':1,'linearity.kvp':80},
 'tables':{
  'technique.kvp.set':[60,60,None,None],
  'technique.kvp.m1':[59.3,58.9,None,None],'technique.kvp.m2':[None,59.1,None,None],'technique.kvp.m3':[None,59.0,None,None],'technique.kvp.m4':[None,59.1,None,None],
  'technique.time.m1':[None,None,402.1,None],'technique.time.m2':[None,None,402.1,None],'technique.time.m3':[None,None,403.1,None],'technique.time.m4':[None,None,402.8,None],
  'technique.hvl.kvp':[60,60,None,None],'technique.hvl.hvl':[1.6,1.56,None,None],
  'technique.repro.mr':[200,200.4,200.1,200.4],
  'linearity.steps.mas':[0.25,0.5,0.75,1,None,None,None,None,None,None],
  'linearity.steps.mr':[44.17,101.5,152.6,200.225,None,None,None,None,None,None]},
 'expected':{'kvpRepro':{'value':0.14,'status':'Pass'},'kvpAccuracy':{'value':1.625,'status':'Pass'},'timerRepro':{'value':0.11,'status':'Pass'},
  'timerAccuracy':{'status':'N/A'},'hvl':{'status':'Pass'},'linearity':{'value':9.785,'status':'Pass'},
  'exposureRepro':{'value':0.0892,'status':'Pass'}},
 'skip':{}}
cases.append(n26)
for c in cases: c['suite']='dental-intraoral.olympus-suite.json'
# the shared definition against the other two suites, with the KaVo and Midmark readings (no completed panoramic or CBCT report exists)
for key,sfx,suite in [('dental-kavo-sample','pano','dental-panoramic.olympus-suite.json'),('dental-midmark-sample','cbct','dental-cbct.olympus-suite.json')]:
    base=[c for c in cases if c['case']==key][0]
    d=copy.deepcopy(base); d['case']=f'dental-shared-{sfx}-from-{key.split("-",1)[1]}'; d['suite']=suite; cases.append(d)
out={'source':"Completed dental reports and the dental Excel templates' own sample readings (Dexcowin V1 Jun 2025 completed report; KaVo V1 and MidmarkProgeny V1 template samples; Nomad Pro 2026 report). Readings and the Excel's own results only, no site or serial data. There is no completed panoramic or CBCT report: the two `dental-shared-*` cases replay the KaVo and Midmark readings against the panoramic and CBCT suites to check that the shared definition evaluates the same.",
 'cases':[]}
order=['case','suite','make','model','unit','cells','tables','expected','skip']
for c in cases:
    d={k:c[k] for k in order if k in c and c[k]!={}}
    out['cases'].append(d)
json.dump(out,open(OUT,'w'),indent=1)
print(len(cases),'cases')
