import sys,importlib,itertools
from pathlib import Path
from tempfile import gettempdir
import numpy as np,pandas as pd
sys.path.insert(0,str(Path(gettempdir())/'binance-bot8012-comparison'))
src=importlib.import_module('indicator-pass')
def load(y,months):
    raw=[];hour=[];fund={}
    for m in months:
        a,b,c=src.data('BTCUSDC',f'{y}-{m:02}',y==2026 and m==11)
        raw.extend(a);hour.extend(c);fund.update(b)
    raw=np.array(raw)
    assert np.all(np.diff(raw[:,0])==60000)
    return raw[:,1:],np.array(hour),np.r_[0,np.cumsum([fund.get(int(t),0)*o for t,o in raw[:,:2]])]
def evaluate(data,keys,fee=.0006,slip=.0002,start=0):
    raw,hour,fund=data
    o,h,l,c=raw.T
    cache={}
    def signals(f,frame,n):
        bars=hour[:len(hour)//frame*frame].reshape(-1,frame,4)
        hi=pd.Series(bars[:,:,0].max(1)); lo=pd.Series(bars[:,:,1].min(1)); p=pd.Series(bars[:,-1,2]); v=pd.Series(bars[:,:,3].sum(1))
        atr=pd.concat([hi-lo,(hi-p.shift()).abs(),(lo-p.shift()).abs()],axis=1).max(axis=1).ewm(alpha=1/14,adjust=False).mean()
        ma=p.ewm(span=3*n,adjust=False).mean()
        fast=p.ewm(span=n,adjust=False).mean()
        style=(ma-ma.shift(n))/atr
        if f=='momentum':
            z=(p-p.shift(n))/atr
            buy=(z>1.25)&(z.shift()<=1.25)&(p>ma);sell=(z<-1.25)&(z.shift()>=-1.25)&(p<ma)
        elif f=='vwap':
            fair=(((hi+lo+p)/3*v).rolling(n).sum()/v.rolling(n).sum()).shift()
            z=(p-fair)/atr
            buy=(z.shift()<-1.5)&(z>=-1.5)&(style.abs()<2)
            sell=(z.shift()>1.5)&(z<=1.5)&(style.abs()<2)
        elif f=='sweep':
            top=hi.rolling(n).max().shift();bottom=lo.rolling(n).min().shift()
            buy=(lo<bottom)&(p>bottom)&(p>=lo+.65*(hi-lo));sell=(hi>top)&(p<top)&(p<=hi-.65*(hi-lo))
        elif f=='cci':
            x=(hi+lo+p)/3; center=x.rolling(n).mean()
            mad=x.rolling(n).apply(lambda a: np.abs(a-a.mean()).mean(),raw=True)
            z=(x-center)/(.015*mad)
            buy=(z.shift()<-100)&(z>=-100)&(style.abs()<2)
            sell=(z.shift()>100)&(z<=100)&(style.abs()<2)
        else:
            obv=(np.sign(p.diff()).fillna(0)*v).cumsum()
            z=obv-obv.ewm(span=n,adjust=False).mean()
            buy=(z>0)&(z.shift()<=0)&(fast>ma)
            sell=(z<0)&(z.shift()>=0)&(fast<ma)
        side=buy.astype(int)-sell.astype(int)
        ix=np.flatnonzero((side!=0)&(atr>0)&(np.arange(len(p))>=max(3*n,60)))
        return list(zip((ix+1)*frame*60,side.to_numpy()[ix],atr.to_numpy()[ix]))
    res={}
    for key in keys:
        f,frame,n,direction,sm,target=key
        if key[:3] not in cache:cache[key[:3]]=signals(f,frame,n)
        ready=start;balance=peak=dd=0.; trades=[]; times=[]
        for i,s,atr in cache[key[:3]]:
            if i<ready or i>=len(raw)-1 or direction and s!=direction:continue
            entry=o[i]*(1+s*slip);dist=sm*atr
            q=np.floor(min(.002,5/(dist+.1+o[i]*.0016))/.001+1e-12)*.001
            if q<.001:continue
            stop=entry-s*dist;tp=entry+s*target*dist
            stop=np.floor(stop/.1)*.1;tp=np.floor(tp/.1)*.1
            end=min(i+5760,len(raw)-1)
            sl=(l[i:end+1]<=stop) if s>0 else (h[i:end+1]>=stop)
            gain=(h[i:end+1]>=tp) if s>0 else (l[i:end+1]<=tp)
            hits=np.flatnonzero(sl|gain)
            j=i+hits[0] if hits.size else end
            px=((min(o[j],stop) if s>0 else max(o[j],stop)) if sl[hits[0]] else tp) if hits.size else c[j]
            x=np.r_[c[i:j],px]*(1-s*slip)
            curve=balance+q*(s*(x-entry)-fee*(x+entry)-s*(fund[i+1:j+2]-fund[i+1]))
            peaks=np.maximum.accumulate(np.r_[peak,curve])[1:];dd=max(dd,float(np.max(peaks-curve)));peak=peaks[-1]
            trades.append(float(curve[-1]-balance));times.append(i);balance=curve[-1];ready=j+120
        res[key]=(len(trades),round(float(balance),2),round(dd,2),round(sum(sorted(trades,reverse=True)[3:]),2),[round(sum(p for p,t in zip(trades,times) if a<=t<b),2) for a,b in zip([0,129600,260640,393120],[129600,260640,393120,len(raw)])])
    return res
families=['momentum','vwap','sweep','cci','obv']
keys=list(itertools.product(families,[2,4,8],[10,18,26],[0,1,-1],[1.5,2.5,3.5],[1.5,2.5,4]))
tr=evaluate(load(2024,range(6,13)),keys)
score=lambda x:x[1]-.7*x[2]+.65*x[3]
shortlist=[]
for f in families:shortlist+=sorted((k for k in keys if k[0]==f and tr[k][0]>=15),key=lambda k:score(tr[k]),reverse=True)[:14]
va=evaluate(load(2025,range(1,13)),shortlist)
picked=[max((k for k in shortlist if k[0]==f),key=lambda k:min(score(tr[k]),score(va[k]))+.2*score(va[k])) for f in families if any(k[0]==f for k in shortlist)]
print('fit',len(keys),[(k,tr[k][:4],va[k][:4]) for k in picked],flush=True)
te=load(2026,range(1,12))
for name,fee,slip in [('base',.0004,.0001),('stress',.0006,.0002),('high',.0008,.0004)]:
    print(name,evaluate(te,picked,fee,slip),flush=True)

