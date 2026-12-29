function Shared(){
 const clamp=(lo,v,hi)=>Math.max(lo,Math.min(hi,v));
 const median=a=>a.length?a.slice().sort((a,b)=>a-b)[Math.floor(a.length/2)]:0;
 function col(n){let k=n+1,x="";while(k>0){x=String.fromCharCode(65+(k-1)%26)+x;k=Math.floor((k-1)/26)}return x}
 function b64(s){
  s=s.trim();let len=Math.floor(s.length*3/4)-(s.endsWith("==")?2:s.endsWith("=")?1:0);
  const arr=new Uint8Array(len);let pos=0;
  for(let start=0;start<s.length;start+=196608){
   let part=atob(s.slice(start,start+196608));
   for(let i=0;i<part.length;i++)arr[pos++]=part.charCodeAt(i);
  }
  return arr;
 }
 function safeQuad(q){
  let a=q[0],b=q[1],c=q[2],d=q[3];
  const sub=(p,r)=>[p[0]-r[0],p[1]-r[1]],det=(p,r)=>p[0]*r[1]-p[1]*r[0],dist=(p,r)=>Math.hypot(p[0]-r[0],p[1]-r[1]);
  if(!q.every((p,i)=>det(sub(q[(i+1)%4],p),sub(q[(i+2)%4],q[(i+1)%4]))>16&&dist(p,q[(i+1)%4])>10))throw Error('四角位置不正确。请从左上角开始，按顺时针顺序框出表格。');
  const i=sub(b,c),j=sub(d,c),delta=[a[0]-b[0]+c[0]-d[0],a[1]-b[1]+c[1]-d[1]],den=det(i,j);
  const g=det(delta,j)/den,k=det(i,delta)/den;
  let W=Math.max(dist(a,b),dist(c,d)),H=Math.max(dist(b,c),dist(d,a));
  let scale=Math.min(1,6000/Math.max(W,H),Math.sqrt(10500000/(W*H)));
  return {q,g,k,W:Math.max(2,Math.round(W*scale)),H:Math.max(2,Math.round(H*scale))};
 }
 function colorWarp(input,w,h,m){
  const {W,H,q,g,k}=m,[a,b,c,d]=q;
  const xx=b[0]-a[0]+g*b[0],xy=d[0]-a[0]+k*d[0],yx=b[1]-a[1]+g*b[1],yy=d[1]-a[1]+k*d[1];
  let result=new Uint8ClampedArray(W*H*4);
  for(let y=0;y<H;y++){
   let v=(y+.5)/H;
   for(let x=0;x<W;x++){
    let u=(x+.5)/W,s=1/(g*u+k*v+1),px=(xx*u+xy*v+a[0])*s-.5,py=(yx*u+yy*v+a[1])*s-.5,idx=4*(y*W+x);
    if(px < -1||py < -1||px>w||py>h){result[idx]=result[idx+1]=result[idx+2]=result[idx+3]=255;continue}
    px=clamp(0,px,w-1);py=clamp(0,py,h-1);
    let ix=Math.floor(px),iy=Math.floor(py),p=4*(iy*w+ix),dx=ix===w-1?0:4,dy=iy===h-1?0:4*w,fx=px-ix,fy=py-iy;
    for(let i=0;i<3;i++,p++)result[idx+i]=(input[p]*(1-fx)+input[p+dx]*fx)*(1-fy)+(input[p+dy]*(1-fx)+input[p+dy+dx]*fx)*fy;
    result[idx+3]=255;
   }
  }
  return result;
 }
 function eachCell(book,cb){for(let r=0;r<book.rows;r++)for(let c=0;c<book.cols;c++){let t=book.cells[r][c];if(t)cb(t,r,c)}}
 function defaultCell(v=''){return {v,rs:1,cs:1,check:false,align:0,weight:0,ink:0,bg:'FFFFFF',fg:'162D32',box:null}}
 function owner(book){
  let ids=Array.from({length:book.rows},()=>Array(book.cols).fill(null));
  eachCell(book,(cell,r,c)=>{for(let j=0;j<cell.rs;j++)for(let i=0;i<cell.cs;i++)ids[j+r][i+c]=[r,c]});
  return ids;
 }
 return {clamp,median,col,b64,safeQuad,colorWarp,eachCell,defaultCell,owner};
}
function Segments(shared){
 'use strict';
 const {col,clamp,median,colorWarp}=shared;
 function bitsToString(a){let s='';for(let i=0;i<a.length;i+=8000)s+=String.fromCharCode.apply(null,a.subarray(i,i+8000));return s}
 function stringToBits(s){let a=new Uint8Array(s.length);for(let i=0;i<s.length;i++)a[i]=s.charCodeAt(i);return a}
 function both(G,w,h){return (function flat(G,w,h){
 const {abs,min,max,floor,ceil,round}=Math;
 if(min(w,h)<42)return null;
 let dark=0;for(let i=0;i<G.length;i++)if(G[i]<116)dark++;
 let freq=new Uint32Array(256),paper=0;
 for(let i=0;i<G.length;i++){let g=G[i];freq[g]++;if(freq[g]>freq[paper])paper=g;}
 function lines(vertical){
   let n=vertical?h:w,total=vertical?w:h,du=vertical?w:1,dv=vertical?1:w;
   let reach=min(7,max(3,floor(min(w,h)/300))),step=max(1,ceil(n/1160)),minVotes=max(10,ceil(n*.26/step));
   let kept=[],hist=new Int32Array(256);
   for(let v=0;v<total;v++){
      hist.fill(0);let best=0,tone=0;
      for(let u=1;u<n-1;u+=step){
         let k=u*du+v*dv,z=G[k];
         if(v>0&&v+1<total&&abs(G[k-dv]-z)<2&&abs(G[k+dv]-z)<2)continue;
         if(v>=reach&&abs(G[k-reach*dv]-z)<3)continue;
         if(v+reach<total&&abs(G[k+reach*dv]-z)<3)continue;
         let score=++hist[z];if(score>best){best=score;tone=z;}
      }
      if(best<minVotes||abs(tone-paper)<2)continue;
      let run=0,longest=0,first=n,last=-1,breaks=0,tight=0,contiguous=0;
      for(let u=0;u<n;u++){
         let z=G[u*du+v*dv];
         if(abs(z-tone)<=1){if(first>u)first=u;last=u;breaks=0;longest=max(longest,++run);contiguous=max(contiguous,++tight);}else{tight=0;if(++breaks>3)run=0;}
      }
      let required=min(76,max(20,n*.33));
      if(longest<required||(contiguous<required&&best<.54*n/step))continue;
      let prev=kept[kept.length-1];
      if(prev&&v-prev.end<=2){
         prev.end=v;
         if(best>prev.score*1.05||(best>=prev.score*.95&&abs(tone-paper)>abs(prev.tone-paper))){prev.at=v;prev.score=best;prev.first=first;prev.last=last;prev.tone=tone;}
      }else kept.push({at:v,start:v,end:v,first,last,tone,score:best});
   }
   return kept.filter(t=>t.end-t.start<9);
 }
 let hor=lines(false);if(hor.length<3||hor.length>2001)return null;
 let vert=lines(true);if(vert.length<3||vert.length>257||(hor.length-1)*(vert.length-1)>20000)return null;

function headerEdge(G,w,h,hor,vert){
 const {abs,max,min,floor,ceil}=Math;
 if(hor.length<4||vert.length<3||hor.length>1999)return false;
 let l=vert[0].at,r=vert[vert.length-1].at,top=vert[0].first,bottom=hor[0].at,tone=hor[0].tone,span=r-l+1;
 let delta=bottom-top,normal=hor[1].at-bottom;
 if(top<0||abs(vert[vert.length-1].first-top)>2||delta<20||delta<normal*1.4||delta>normal*2.7||span<w*.6||top>h*.12||abs(vert[0].tone-tone)>3||abs(vert[vert.length-1].tone-tone)>3)return false;
 let ratio=(y,allowed)=>{
   let n=0;for(let x=l;x<=r;x++)if(abs(G[y*w+x]-tone)<=allowed)n++;return n/span;
 };
 if(ratio(top,2)<.96||ratio(top+3,3)<.80)return false;
 let seam=-1;
 for(let y=top+floor(delta*.66);y>=top+ceil(delta*.34);y--){
   if(ratio(y,1)>=.93&&ratio(y+3,3)<.28&&ratio(y-3,3)>.7){seam=y;break;}
 }
 if(seam<0)return false;
 let low=r,high=l,prev=-1,runs=0,ht=seam-top,ink=0;
 for(let x=l+3;x<=r-3;x++){
    let hits=0;
    for(let y=top+2;y<seam-1;y++)if(abs(G[y*w+x]-tone)>18)hits++;
    if(!hits)continue;ink+=hits;
    if(prev<0||x-prev>=max(7,ht*.8))runs++;
    low=min(low,x);high=max(high,x);prev=x;
 }
 if(!runs||ink<max(6,ht*.8))return false;
 let entry=at=>({at,start:at,end:at,first:l,last:r,tone,score:span});
 hor.unshift(entry(top),entry(seam));
 let divisions=0;
 for(let v of vert.slice(1,-1)){
   let votes=0;
   for(let y=top+2;y<seam-1;y++){
     let p=y*w+v.at,z=G[p];if(z===tone&&G[p-3]!==z&&G[p+3]!==z)votes++;
   }
   if(votes>.6*ht)divisions++;
 }
 return divisions===0&&runs===1&&abs((high+low)-(l+r))<=max(12,span*.08)&&high-low>=ht*.7&&(high-low>=ht*1.6||vert.some((v,i)=>i>0&&i<vert.length-1&&v.at>low&&v.at<high))
}
let title=headerEdge(G,w,h,hor,vert);
if((vert.length-1)*(hor.length-1)>20000)return null;
 function supported(arr,opposite,sz){
   let a=opposite[0].at,b=opposite[opposite.length-1].at,tolerance=max(4,min(12,floor(sz/100)));
   if(b-a<sz*.56)return false;
   if(arr.some((q,i)=>i&&q.at-arr[i-1].at<5))return false;
   const reaches=q=>abs(q.first-a)<=tolerance&&abs(q.last-b)<=tolerance;
   return reaches(arr[0])&&reaches(arr[arr.length-1]);
 }
 if(!supported(hor,vert,w)||!supported(vert,hor,h))return null;
 let L=vert[0].at,T=hor[0].at,W=vert[vert.length-1].at-L+1,H=hor[hor.length-1].at-T+1;
 let x=vert.map(l=>l.at-L),y=hor.map(l=>l.at-T);x[x.length-1]=W;y[y.length-1]=H;
 return {W,H,L,T,x,y,title,flat:true,straight:true,stats:{clip:false},vx:vert.map(l=>l.tone),hy:hor.map(l=>l.tone)};
})(G,w,h)||(function findFuzzy(G,w,h){
 const {min,max,abs,ceil,floor,round}=Math;
 if(min(w,h)<58)return null;
 // This path only accepts a framed rectangular grid reaching nearly to all four sides.
 function scan(vertical){
   let n=vertical?h:w,across=vertical?w:h,du=vertical?w:1,dv=vertical?1:w,step=max(1,ceil(n/640)),hist=new Int32Array(256),med=new Int32Array(across),density=new Float32Array(across),bgFreq=new Int32Array(256);
   
   for(let v=0;v<across;v++){
      hist.fill(0);let cnt=0;
      for(let u=1;u<n-1;u+=step){let z=G[u*du+v*dv];hist[z]++;cnt++;}
      
      let k=0,m=0;for(;m<255;m++)if((k+=hist[m])>=cnt*.5)break;
      med[v]=m;bgFreq[m]++;
      let near=0;
      for(let c=max(0,m-8);c<=min(m+8,255);c++)near+=hist[c];
      density[v]=near/cnt;
   }
   let paper=0;for(let m=1;m<256;m++)if(bgFreq[m]>bgFreq[paper])paper=m;
   let reach=min(6,max(3,floor(min(w,h)/320))),found=[];
   for(let v=0;v<across;v++){
      let tone=med[v],diff=abs(tone-paper);
      let outside=v<=4||v>=across-5;
      if(diff<6||density[v]<(outside?.76:.57))continue;
      let a=v>=reach?med[v-reach]:paper,b=v+reach<across?med[v+reach]:paper;
      if(abs(a-tone)<5||abs(b-tone)<5)continue;
      let immediate=max(v>0?abs(med[v-1]-tone):0,v+1<across?abs(med[v+1]-tone):0);
      if(immediate<3)continue;
      let qualified=0,lim=min(8,max(3,floor(diff*.5))),longest=0,run=0,gap=0,lead=0,tail=0,band=max(6,min(20,floor(n/18)));
      for(let u=0;u<n;u++){
         if(abs(G[u*du+v*dv]-tone)<=lim){qualified++;
            if(u<band)lead++;if(n-u<=band)tail++;
            gap=0;longest=max(longest,++run);
         }else if(++gap>4)run=0;
      }
      if(qualified<n*(outside?.68:.53)||longest<min(90,max(26,n*.35))||(outside&&(lead<band*.38||tail<band*.38)))continue;
      let score=diff*density[v],last=found[found.length-1];
      if(last&&v-last.end<=3){
        last.end=v;if(score>last.score){last.at=v;last.tone=tone;last.score=score;}
      }else found.push({at:v,end:v,tone,score});
   }
   if(found.length<3||found[0].at>4||found[found.length-1].at<across-5||found.some((f,i)=>i>0&&f.at-found[i-1].at<6))return null;
   let base=round((found[0].tone+found[found.length-1].tone)/2);
   if(abs(base-paper)>=15&&abs(found[0].tone-found[found.length-1].tone)<=9){
      let known=new Uint8Array(across);
      for(let l of found)for(let j=max(0,l.at-5);j<=min(across-1,l.at+5);j++)known[j]=1;
      for(let v=6;v<across-6;v++){
          if(known[v]||abs(med[v-reach]-base)<7||abs(med[v+reach]-base)<7)continue;
          let run=0,gap=0,longest=0,hits=0;
          for(let u=0;u<n;u++){
            let k=u*du+v*dv,z=G[k];
            if(abs(z-base)<=8&&abs(G[k-dv*reach]-z)>=6&&abs(G[k+dv*reach]-z)>=6){
              hits++;gap=0;longest=max(longest,++run);
            }else if(++gap>3)run=0;
          }
          if(hits>=.27*n&&longest>=min(77,max(28,n*.24))){
             found.push({at:v,end:v,tone:base,score:hits});
             for(let j=v-5;j<=v+5;j++)known[j]=1;
          }
      }
      found.sort((a,b)=>a.at-b.at);
   }
   return found;
 }
 const hor=scan(false);if(!hor)return null;
 const ver=scan(true);if(!ver||ver.length>257||(ver.length-1)*(hor.length-1)>20000)return null;
 const L=ver[0].at,T=hor[0].at,W=ver[ver.length-1].at-L+1,H=hor[hor.length-1].at-T+1;
 const x=ver.map(r=>r.at-L),y=hor.map(r=>r.at-T);
 x[x.length-1]=W;y[y.length-1]=H;
 return {W,H,L,T,x,y,flat:true,fuzzy:true,straight:true,stats:{clip:false},vx:ver.map(r=>r.tone),hy:hor.map(r=>r.tone)};
})(G,w,h)}
function probe(G,W,H,vertical){
const {min,max,ceil,abs,floor}=Math, round=x=>x%1===.5&&floor(x)%2===0?floor(x):Math.round(x),at=(s,u)=>s.Intercept+s.Slope*u;
let dark=0;for(let i=0;i<G.length;i++)if(G[i]<116)dark++;
const along=vertical?H:W,across=vertical?W:H,du=vertical?W:1,dv=vertical?1:W,rad=max(2,min(9,floor(min(along,across)/350))),tol=max(2,min(6,floor(min(along,across)/580))),stride=max(1,floor((along+260)/261)),polarity=dark>G.length*.58?-1:1;
function Ridge(u,v){
 if(v<0||v>=across||u<0||u>=along)return 0;
 let pos=u*du+v*dv, center=G[pos];
 return min(v<rad?255:(G[pos-rad*dv]-center)*polarity,v+rad>=across?255:(G[pos+rad*dv]-center)*polarity);
}
let strength=0;
function Near(u,v,radius){
 let found=-1; strength=0;
 let a=max(0,v-radius),b=min(across-1,v+radius);
 for(let j=a;j<=b;j++){
    let val=Ridge(u,j);if(val<14)continue;
    let score=min(105,val)-abs(j-v)*7;
    if(score>strength){strength=score;found=j;}
 }
 return found;
}
function Samples(){
 let hits=[];let side=max(2,min(7,rad+1));
 for(let u=side;u<along-side;u+=stride){
    let added=0;
    for(let v=0;v<across;v++){
      let signal=Ridge(u,v);if(signal<18)continue;
      if(v>0&&Ridge(u,v-1)>signal||v+1<across&&Ridge(u,v+1)>=signal)continue;
      if(Near(u-side,v,1)<0||Near(u+side,v,1)<0)continue;
      hits.push(u,v);if(++added>245)break;v++;
    }
 }
 return new Int32Array(hits)
}
function Refine(line){
 let sample=max(1,floor(along/1000));
 for(let pass=0;pass<3;pass++){
    let radius=pass==0?tol+2:tol;
    let su=0,sv=0,suu=0,suv=0,total=0;
    for(let u=0;u<along;u+=sample){
       let v=Near(u,round(at(line,u)),radius);
       if(v<0)continue;
       let wt=min(75,max(10,strength));su+=wt*u;sv+=wt*v;suu+=wt*u*u;suv+=wt*u*v;total+=wt;
    }
    let denom=total*suu-su*su;
    if(total<1||denom<=1)return false;
    line.Slope=(total*suv-su*sv)/denom;line.Intercept=(sv-line.Slope*su)/total;
 }
 if(abs(line.Slope)>.205)return false;
 let groups=floor((along+sample-1)/sample),lengths=new Int32Array(groups+1),good=new Int32Array(groups),longest=0,run=0,silence=0,solid=0;
 for(let i=0;i<groups;i++){
   let u=i*sample,v=Near(u,round(at(line,u)),max(1,tol-1));
   if(v>=0&&strength>=11){
     good[i]=1;if(strength>24)solid++;run++;silence=0;longest=max(run,longest);
   }else if(++silence>max(2,floor(5/sample))){run=0;}
   lengths[i+1]=lengths[i]+good[i];
 }
 if(lengths[groups]<groups*.20||longest<min(groups*.12,max(12,groups*.067)))return false;
 let win=min(floor(groups/4),max(8,min(28,floor(groups/32)))),first=-1,last=-1,begin=-1,end=-1,weight=0;
 for(let i=0;i<=groups-win;i++){
    if(lengths[i+win]-lengths[i]<win*.72)continue;
    if(begin<0||i-end>max(8,groups*.047))begin=i;
    end=i+win;
    let hits=lengths[end]-lengths[begin];
    if(hits>weight){weight=hits;first=begin;last=end-1;}
 }
 if(first<0||(last-first)<groups*.205||weight<max(groups*.18,(last-first)*.60))return false;
 while(first<last&&good[first]==0)first++;
 while(last>first&&good[last]==0)last--;
 line.From=first*sample;line.To=last*sample;line.Rank=weight+floor(solid/4);
 return true;
}
let points=Samples(),result=[],center=floor(along/2),margin=floor(along/8)+10,size=across+2*margin,counts=new Int32Array(size),best=new Int32Array(size),bestSlope=new Float64Array(size);
let half=min(320,max(24,ceil(.19*along/tol))),minVotes=max(12,floor(along/stride*.17));
if(points.length<2*minVotes)return [];
for(let k=-half;k<=half;k++){
 counts.fill(0);let slope=k*.19/half;
 for(let n=0;n<points.length;n+=2){
   let bin=Math.trunc(points[n+1]+margin+.5-(points[n]-center)*slope);
   if(bin>0&&bin<size-1)counts[bin]++;
 }
 let sum=0;
 for(let i=0;i<size;i++){
   sum+=counts[i];if(i>2*tol)sum-=counts[i-2*tol-1];
   if(i<2*tol||sum<minVotes)continue;
   let m=i-tol,score=sum*2+counts[m]+counts[m-1]+counts[m+1];
   if(score>best[m]){best[m]=score;bestSlope[m]=slope;}
 }
}
let minGap=max(5,2*tol+1),tested=0,bins=[];
for(let j=tol;j<size-tol;j++)if(best[j]>0&&best[j]>=best[j-1]&&best[j]>best[j+1])bins.push(j);
bins.sort((a,b)=>best[b]-best[a]);
for(let m of bins){
 if(++tested>650||result.length>350)break;
 let v=m-margin;
 if(result.some(l=>abs(at(l,center)-v)<minGap))continue;
 let s={Slope:bestSlope[m],Intercept:v-center*bestSlope[m]};
 if(!Refine(s))continue;
 let mid=floor((s.From+s.To)/2);
 if(result.some(l=>abs(at(l,mid)-at(s,mid))<minGap))continue;
 result.push(s);
}
return result.sort((a,b)=>at(a,center)-at(b,center));
}
function bound(raw,w,h){
  const {abs,floor,ceil,max,min,round}=Math,at=(s,u)=>s.Intercept+s.Slope*u,reaches=(l,u,e)=>u>=l.From-e&&u<=l.To+e,cross=(l,v)=>{let x=(v.Intercept+v.Slope*l.Intercept)/(1-v.Slope*l.Slope);return [x,at(l,x)]},count=(a,fn)=>a.filter(fn).length,med=a=>a.slice().sort((a,b)=>a-b)[floor(a.length/2)]||0;
  const eps=min(19,max(8,floor(max(w,h)/170))),gap=max(6,floor(min(w,h)/320)),X=floor(w/2),Y=floor(h/2);
  function ordered(all,middle){
    let result=[];
    for(let s of all.slice().sort((a,b)=>b.Rank-a.Rank))if(!result.some(t=>abs(at(t,middle)-at(s,middle))<gap))result.push(s);
    return result.sort((a,b)=>at(a,middle)-at(b,middle));
  }
  function meets(l,v){let [x,y]=cross(l,v);return reaches(l,x,eps)&&reaches(v,y,eps);}
  function widthMatch(l,left,right){let a=max(0,cross(l,left)[0]),b=min(w-1,cross(l,right)[0]);return abs(l.From-a)<max(10,eps+3)&&abs(l.To-b)<max(10,eps+3);}
  function fit(lines,left){
    let pts=lines.map(s=>{let x=left?s.From:s.To;return [x,at(s,x)];}).sort((a,b)=>a[1]-b[1]);
    let n=max(1,floor(pts.length/3)),avg=(a,j)=>a.reduce((acc,v)=>acc+v[j],0)/a.length;
    let x0=avg(pts.slice(0,n),0),x1=avg(pts.slice(-n),0),y0=avg(pts.slice(0,n),1),y1=avg(pts.slice(-n),1);
    let slope=min(.18,max(-.18,(x1-x0)/max(1,y1-y0))),intercept=med(pts.map(p=>round(p[0]-slope*p[1])));
    return {Slope:slope,Intercept:intercept,From:Math.trunc(pts[0][1]),To:Math.trunc(pts[pts.length-1][1])}
  }
  let hs=ordered(raw.h,X),vs=ordered(raw.v,Y),startH=hs.slice(),stats={ordered:[hs.length,vs.length],eps,gap};
  if(hs.length<3||vs.length<3)return {fail:"few lines",stats};
  let threshold=max(2,ceil(hs.length*.18)),best=max(...vs.map(v=>count(hs,l=>meets(l,v))));
  threshold=max(2,min(threshold,ceil(best*.23)));
  vs=vs.filter(v=>count(hs,s=>meets(s,v))>=threshold);
  if(vs.length<3)return {fail:"few verticals",stats};
  let required=max(2,ceil(vs.length*.31));
  hs=hs.filter(l=>count(vs,v=>meets(l,v))>=required);
  if(hs.length<3)return {fail:"few horizontals",stats};
  vs=vs.filter(v=>count(hs,s=>meets(s,v))>=max(2,hs.length*.18));
  if(vs.length<3)return {fail:"vertical cull",stats};
  let pitch=max(6,med(hs.slice(1).map((l,i)=>round(at(l,X)-at(hs[i],X)))));
  stats.filtered=[hs.length,vs.length];stats.pitch=pitch;
  for(let l of startH){
    if(hs.includes(l))continue;
    let y=at(l,X),dist=min(abs(y-at(hs[0],X)),abs(y-at(hs[hs.length-1],X)));
    if(dist<1.8*pitch&&widthMatch(l,vs[0],vs[vs.length-1]))hs.push(l);
  }
  hs.sort((a,b)=>at(a,X)-at(b,X));
  if(hs.length>=8){
    while(hs.length>4&&at(hs[1],X)-at(hs[0],X)>pitch*3.2)hs.shift();
    while(hs.length>4&&at(hs[hs.length-1],X)-at(hs[hs.length-2],X)>pitch*3.2)hs.pop();
  }
  let exL=hs.filter(l=>cross(l,vs[0])[0]-l.From>eps*2),exR=hs.filter(l=>l.To-cross(l,vs[vs.length-1])[0]>eps*2);
  if(exL.length>=hs.length*.4)vs.unshift(fit(exL,true));
  if(exR.length>=hs.length*.4)vs.push(fit(exR,false));
  let left=vs[0],right=vs[vs.length-1],top=hs[0],bottom=hs[hs.length-1],q=[cross(top,left),cross(top,right),cross(bottom,right),cross(bottom,left)];
  if(q.some(([x,y])=>x<-.12*w||x>1.12*w||y<-.12*h||y>1.12*h))return {fail:"out of frame",stats,q};
  let area=0;
  for(let i=0;i<4;i++)area+=q[i][0]*q[(i+1)%4][1]-q[i][1]*q[(i+1)%4][0];
  if(area<.35*w*h||hs.length*vs.length>25500)return {fail:"area",stats,q};
  let leftIn=count(hs,s=>s.From<=max(0,cross(s,left)[0])+eps),rightIn=count(hs,s=>s.To>=min(w-1,cross(s,right)[0])-eps);
  if(max(leftIn,rightIn)<hs.length*.46||min(leftIn,rightIn)<1)return {fail:"side",stats,q};
  let up=count(vs,v=>v.From+eps*2<cross(top,v)[1]),down=count(vs,v=>v.To-eps*2>cross(bottom,v)[1]);
  if(up>=max(2,vs.length*.5)||down>=max(2,vs.length*.5))return {fail:"top-bottom",stats,q};
  let crop=q.some(([x,y])=>x< -2||x>w+2||y< -2||y>h+2);
  stats.accepted=[hs.length,vs.length];stats.sides=[leftIn,rightIn,up,down];stats.clip=crop;
  let straight=!crop&&[top,bottom].every(l=>abs(l.Slope*w)<.45)&&[left,right].every(l=>abs(l.Slope*h)<.45);
  if(straight){
     let vx=vs.map(v=>round(at(v,Y))),hy=hs.map(l=>round(at(l,X))),L=max(0,vx[0]),T=max(0,hy[0]),W=min(w,vx[vx.length-1]+1)-L,H=min(h,hy[hy.length-1]+1)-T;
     if(W<20||H<20)return {fail:"too small",stats,q};
     let x=vx.map(v=>v-L),y=hy.map(v=>v-T);x[0]=y[0]=0;x[x.length-1]=W;y[y.length-1]=H;
     if([x,y].some(ar=>ar.some((z,i)=>i>0&&z-ar[i-1]<5)))return {fail:"axes",stats,q};
     return {x,y,W,H,L,T,stats,q,straight:true};
  }
  q=q.map(([x,y])=>[x+.5,y+.5]);
  const sub=(a,b)=>[a[0]-b[0],a[1]-b[1]],add=(a,b)=>[a[0]+b[0],a[1]+b[1]],mul=(a,t)=>[t*a[0],t*a[1]],det=(a,b)=>a[0]*b[1]-a[1]*b[0],length=(a,b)=>Math.hypot(...sub(a,b));
  let [a,b,c,d]=q,i=sub(b,c),j=sub(d,c),delta=add(sub(a,b),sub(c,d)),denom=det(i,j),g=det(delta,j)/denom,k=det(i,delta)/denom;
  let W=max(length(a,b),length(d,c)),H=max(length(a,d),length(b,c)),scale=min(1,7200/max(W,H),Math.sqrt(16000000/(W*H)));W=round(W*scale);H=round(H*scale);
  function local(p){
    let x=add(sub(b,a),mul(sub(b,p),g)),y=add(sub(d,a),mul(sub(d,p),k)),rhs=sub(p,a);
    return [det(rhs,y)/det(x,y),det(x,rhs)/det(x,y)];
  }
  function flatten(lines,near,far,size,vertical){
    let axis=Array(lines.length).fill(0);axis[axis.length-1]=size;
    for(let t=1;t<lines.length-1;t++){
      let l=lines[t],a=local(vertical?cross(near,l):cross(l,near))[vertical?0:1],b=local(vertical?cross(far,l):cross(l,far))[vertical?0:1];
      if(!Number.isFinite(a+b)||abs(a-b)>.075||a+b<=0||a+b>=2)return null;
      axis[t]=round((a+b)*size*.5);
    }
    if(axis.some((x,i)=>i&&x-axis[i-1]<5))return null;
    return axis;
  }
  let x=flatten(vs,top,bottom,W,true),y=flatten(hs,left,right,H,false);
  if(x==null||y==null)return {fail:"flatten",q,x,y,stats};
  return {x,y,W,H,stats,q,g,k};
}
function rectify(G,w,h,m) {
let {q,W,H,g,k}=m,[a,b,c,d]=q;
let xx=b[0]-a[0]+g*b[0],xy=d[0]-a[0]+k*d[0],yx=b[1]-a[1]+g*b[1],yy=d[1]-a[1]+k*d[1],fit=new Uint8ClampedArray(W*H);
for(let y=0;y<H;y++){
 let v=(y+.5)/H;
 for(let x=0;x<W;x++){
   let u=(x+.5)/W,scale=1/(g*u+k*v+1),px=(xx*u+xy*v+a[0])*scale-.5,py=(yx*u+yy*v+a[1])*scale-.5;
   if(px< -1||py< -1||px>w||py>h){fit[y*W+x]=255;continue;}
   px=Math.max(0,Math.min(w-1,px));py=Math.max(0,Math.min(h-1,py));
   let ix=Math.floor(px),iy=Math.floor(py),p=iy*w+ix,dx=ix==w-1?0:1,dy=iy==h-1?0:w,fx=px-ix,fy=py-iy;
   let t=G[p]*(1-fx)+G[p+dx]*fx,bm=G[p+dy]*(1-fx)+G[p+dy+dx]*fx;
   fit[y*W+x]=t*(1-fy)+bm*fy;
 }
}
return new Uint8Array(fit.buffer);
}
function computeGrid(G,m){
const {W,H}=m,{min,max,floor,abs}=Math;
let dark=0;for(let i=0;i<G.length;i++)if(G[i]<116)dark++;
const neg=dark>.58*G.length;
function DarkLine(u,v,vertical,delta){
 let size=vertical?W:H;
 if(v<delta||v>=size-delta)return 0;
 let q=vertical?u*W+v:v*W+u,side=vertical?delta:delta*W,z=G[q],a=G[q-side]-z,b=G[q+side]-z;
 return neg?min(-a,-b):min(a,b);
}
// Capturing a tab can shift a divider's gray level when the fill changes
// from a colored header to white. Check for a narrow continuous ridge along
// the known axis before joining two cells. Do not infer a line from text alone.
function localDivider(vertical,pos,first,last){
 const span=last-first;
 if(span<12)return false;
 const skip=max(2,min(5,floor(span/12))),n=span-2*skip;
 const band=max(2,Math.ceil(n*.2)),delta=max(2,min(4,Math.round(min(W,H)/250)));
 for(let shift of [0,-1,1]){
   let hit=0,start=0,end=0;
   for(let j=0;j<n;j++){
     const u=first+skip+j;
     if(DarkLine(u,pos+shift,vertical,delta)>=14){
       hit++;if(j<band)start++;if(j>=n-band)end++;
     }
   }
   if(hit>=(shift ? .92 : .8)*n && start>=.65*band && end>=.65*band)return true;
 }
 return false;
}
function Strength(vertical,pos,first,last,width,flexible){
 let len=last-first;if(len<5)return 1;
 if(flexible&&(vertical?m.extraX:m.extraY)&&(vertical?m.extraX:m.extraY).includes(pos))return 1;
 if((m.ridge||m.fuzzy)&&flexible){
   let skip=min(5,max(1,floor(len/9))),delta=min(5,max(2,Math.round(min(W,H)/280))),seen=0,take=0,score=0,quiet=0,pencil=0,nearby=0,interior=0;
   for(let u=first+skip;u<last-skip;u++){
      let d=DarkLine(u,pos,vertical,delta);take++;
      if(d>6)seen++;
      if(delta>3){
       const e=DarkLine(u,pos,vertical,3);
       if(e>=2)nearby++;
       interior+=Math.max(-18,Math.min(18,e));
      }
      if(d>1)quiet++;if(DarkLine(u,pos,vertical,1)>=2)pencil++;
      score+=Math.max(-24,Math.min(24,d));
   }
   if(take>=4){
    if(nearby/take>=.67&&interior/take>=2||pencil/take>=.73||score/take>=5&&seen/take>=.57||quiet/take>=.70&&score/take>1)return .92;
    if(score/take<3||seen/take<.33)return m.flat&&localDivider(vertical,pos,first,last) ? .92 : .06;
   }
 }
 if(m.flat&&m.vx&&m.hy&&flexible){
   let tone=vertical?m.vx[m.x.indexOf(pos)]:m.hy[m.y.indexOf(pos)],skip=Math.max(1,Math.min(5,Math.floor(len/13))),total=0,found=0;
   for(let u=first+skip;u<last-skip;u++){
      let val=G[vertical?u*W+pos:pos*W+u];total++;
      if(abs(val-tone)<=(m.fuzzy?8:2))found++;
   }
   let agreement=found/max(1,total);
   if(agreement>.79)return agreement;
   if(agreement<.3)return localDivider(vertical,pos,first,last) ? .92 : agreement;
 }
 let edge=false,reach=max(2,min(5,floor(len/14)));
 let border=max(1,min(6,floor(len/17))),step=max(1,floor(len/440)),count=0,hit=0,left=0,right=0,ln=0,rn=0,delta=max(2,min(7,width+1));
 for(let i=first+border;i<last-border;i+=step){
   let yes=false,radius=flexible?width:0;
   for(let j=-radius;j<=radius;j++)if(DarkLine(i,pos+j,vertical,delta)>13){yes=true;break;}
   if(yes){hit++;if(i-first<border+reach||last-i<=border+reach)edge=true;}count++;
   if(i-first<len*.23){ln++;if(yes)left++;}
   if(last-i<len*.23){rn++;if(yes)right++;}
 }
 let ratio=hit/max(1,count);if(!flexible)return ratio;
 let l=left/max(1,ln),r=right/max(1,rn);
 if(ratio<.36||(!edge&&ratio<.81)||(l<.32&&r<.32&&ratio<.79))return .22*ratio;
 return .46*ratio+.30*max(l,r)+.24*min(l,r);
}
function crosses(vertical,pos,crossings,d){
 let supported=0,usable=0,delta=max(2,min(7,d+1));
 for(let k=1;k<crossings.length;k++){
    let a=crossings[k-1],b=crossings[k],len=b-a;
    if(len<8)continue;
    usable++;
    let skip=min(4,max(1,floor(len/16))),band=min(6,max(2,floor(len/12)));
    let lead=0,tail=0,all=0,count=0;
    for(let t=a+skip;t<b-skip;t++){
       count++;if(DarkLine(t,pos,vertical,delta)<=13)continue;
       all++;
       if(t<a+skip+band)lead++;
       if(t>=b-skip-band)tail++;
    }
    if(lead>0&&tail>0&&all>=.76*count)supported++;
 }
 return usable>0&&supported>=max(1,Math.ceil(.46*usable));
}
function hasStraight(vertical,pos,first,last,d) {
  let n=last-first,need=min(32,max(6,Math.ceil(n*.25)));
  for(let j=-d;j<=d;j++){
   let run=0,miss=0;
   for(let i=first+1;i<last-1;i++){
     if(DarkLine(i,pos+j,vertical,d+1)>13){miss=0;if(++run>=need)return true;}
     else if(++miss>1)run=0;
   }
  }
  return false;
}
function refine(axis,vert,crossings){
 let across=vert?W:H,along=vert?H:W,d=max(2,min(5,floor(min(across,along)/450))),line=new Float64Array(across+1);
 for(let i=3;i<across-3;i++)line[i]=Strength(vert,i,0,along,d,false);
 let gaps=axis.slice(1).map((x,i)=>x-axis[i]).sort((a,b)=>a-b),pitch=max(10,gaps[floor(gaps.length/2)]),margin=max(5,min(20,floor(pitch/3)));
 let result=[0];
 for(let i=1;i<axis.length-1;i++){
   let search=min(max(4,min(24,floor(pitch/4))),floor(min(axis[i]-axis[i-1],axis[i+1]-axis[i])/3));
   let best=axis[i],maxScore=0;
   for(let j=axis[i]-search;j<=axis[i]+search;j++){
      let value=line[j]+.35*(line[j-1]+line[j+1])-.008*abs(j-axis[i]);
      if(value>maxScore){best=j;maxScore=value;}
   }
   if(maxScore<.20||(abs(best-axis[i])>3&&!crosses(vert,best,crossings,d)))best=axis[i];
   if(best>=result[result.length-1]+5&&best<across-4)result.push(best);
 }
 result.push(across);let baseline=result.slice();
 for(let i=1;i<baseline.length;i++){
   let a=baseline[i-1],b=baseline[i];if(b-a<max(10,margin*2))continue;
   let peaks=[];
   for(let pos=a+margin;pos<=b-margin;pos++)if(line[pos]>.60&&line[pos]>=line[pos-1]&&line[pos]>line[pos+1])peaks.push(pos);
   for(let peak of peaks.sort((a,b)=>line[b]-line[a]))if(result.every(t=>abs(t-peak)>=margin)&&crosses(vert,peak,crossings,d))result.push(peak);
 }
 return result.sort((a,b)=>a-b);
}
let X=m.flat?m.x:refine(m.x,true,m.y),Y=m.flat?m.y:refine(m.y,false,X);
 function supported(axis,vertical,orth){
  const width=min(4,max(2,floor(min(W,H)/500)));
  if(axis.length<4||orth.length<4)return axis;
  const keep=axis.filter((z,i)=>{
    if(i===0||i===axis.length-1)return true;
    let hits=0;
    for(let j=1;j<orth.length;j++)
      if(Strength(vertical,z,orth[j-1],orth[j],width,true)>=.72)hits++;
    return hits>=max(1,Math.ceil((orth.length-1)*.10));
  });
  return keep.length>=3&&keep.length>=axis.length*.54?keep:axis;
 }
 if(!m.flat){
   X=supported(X,true,Y);Y=supported(Y,false,X);
 }
 let rows=Y.length-1,cols=X.length-1,parent=Array.from({length:rows*cols},(_,i)=>i),tol=min(4,max(2,floor(min(W,H)/500)));
const root=v=>{while(v!=parent[v]){parent[v]=parent[parent[v]];v=parent[v];}return v;};
const v=Array.from({length:rows},()=>Array(cols).fill(0)),h=Array.from({length:rows},()=>Array(cols).fill(0)),vSeen=Array(cols).fill(0),hSeen=Array(rows).fill(0);
for(let r=0;r<rows;r++)for(let c=0;c<cols;c++){
 if(c>0){
    v[r][c]=(r===0&&m.title)?0:Strength(true,X[c],Y[r],Y[r+1],tol,true);
    if(m.stats.clip&&(r===0||r+1===rows)&&v[r][c]>=.32&&v[r][c]<.56&&!hasStraight(true,X[c],Y[r],Y[r+1],tol))v[r][c]*=.45;
    if(v[r][c]>.46)vSeen[c]++;
 }
 if(r>0){
    h[r][c]=Strength(false,Y[r],X[c],X[c+1],tol,true);
    if(m.stats.clip&&(c===0||c+1===cols)&&h[r][c]>=.32&&h[r][c]<.56 &&!hasStraight(false,Y[r],X[c],X[c+1],tol))h[r][c]*=.45;
    if(h[r][c]>.46)hSeen[r]++;
 }
}
for(let r=0;r<rows;r++)for(let c=0;c<cols;c++){
 let index=r*cols+c;
 if(c>0&&vSeen[c]>=max(1,rows*.18)&&v[r][c]<.37)parent[root(index)]=root(index-1);
 if(r>0&&hSeen[r]>=max(1,cols*.18)&&h[r][c]<.37)parent[root(index)]=root(index-cols);
}
let ids=parent.map((_,i)=>root(i)),groups={},merges=[],rejected=[];
for(let i=0;i<ids.length;i++)(groups[ids[i]]||(groups[ids[i]]=[])).push(i);
function letter(c){let s='';for(let n=c+1;n>0;n=floor((n-1)/26))s=String.fromCharCode(65+(n-1)%26)+s;return s}
for(let group of Object.values(groups)){
 if(group.length==1)continue;
 let r1=min(...group.map(i=>floor(i/cols))),r2=max(...group.map(i=>floor(i/cols))),c1=min(...group.map(i=>i%cols)),c2=max(...group.map(i=>i%cols));
 let rectangle=(r2-r1+1)*(c2-c1+1)==group.length;
 if(rectangle)for(let index of group){let r=floor(index/cols),c=index%cols;if((r>r1&&h[r][c]>.55)||(c>c1&&v[r][c]>.55)){rectangle=false;break;}}
 for(let index of group)ids[index]=rectangle?r1*cols+c1:index;
 (rectangle?merges:rejected).push(letter(c1)+(r1+1)+":"+letter(c2)+(r2+1));
}
return {X,Y,rows,cols,ids,merges,rejected,h,v,hSeen,vSeen};
}
function subtleInk(G,W,bx,by,w,h,bg,contrast,spread,invert){
 const {max,min,floor,round}=Math;
 let t=max(16,round(contrast*.67),round(spread*1.75)),limit=max(3,min(10,round(h*.19)));
 let stroke=0,center=0,inc=invert?1:-1;
 const ix=max(1,min(4,floor(w/17))),iy=max(1,min(3,floor(h/9)));
 for(let y=iy;y<h-iy;y++)for(let x=ix;x<w-ix;x++){
   let k=(by+y)*W+bx+x;
   if((G[k]-bg)*inc<t)continue;
   let near=0,sum=0;
   for(let a=-1;a<=1;a++)for(let b=-1;b<=1;b++){
     let d=(G[k+a*W+b]-bg)*inc;
     if(d>t*.78)near++;
     sum+=d;
   }
   if(near>=4&&sum/9>=t*.54)stroke++;
   if(near>=6&&sum/9>=t*.64)center++;
   if(stroke>=limit||center>=3)return true;
 }
 return false;
}
function readcells(G,W,H,grid) {
 const {X,Y,cols,rows,ids}=grid;const {max,min,abs,floor,round}=Math;
 const grouped={};
 for(let i=0;i<ids.length;i++){
   let id=ids[i],r=floor(id/cols),c=id%cols,ref=col(c)+(r+1);
   let g=grouped[ref]||{ref,id,r,c,rs:1,cs:1,left:X[c],top:Y[r],pieces:[],align:1,weight:0,inkHeight:0,mark:false};
   grouped[ref]=g;g.rs=max(g.rs,floor(i/cols)-r+1);g.cs=max(g.cs,i%cols-c+1);
 }
 const dst=new Uint8Array(W*H);dst.fill(255);
 function one(o){
  const outerW=X[o.c+o.cs]-o.left,outerH=Y[o.r+o.rs]-o.top;
  o.w=outerW;o.h=outerH;
  let inset=max(1,min(4,floor(min(outerW,outerH)/14))),w=outerW-2*inset,h=outerH-2*inset,bx=o.left+inset,by=o.top+inset,total=w*h;
  if(w<3||h<3)return;
  const hist=new Int32Array(256);
  for(let y=by;y<by+h;y++)for(let k=y*W+bx,e=k+w;k<e;k++)hist[G[k]]++;
  const Tone=f=>{let k=max(1,floor(total*f));for(let j=0;j<256;j++)if((k-=hist[j])<=0)return j;return 255};
  let mid=Tone(.5),dark=Tone(.008),light=Tone(.992),invert=mid<145&&light-mid>mid-dark;
  if(mid<145&&light-mid<19&&total>900&&Tone(.9985)-mid>max(30,mid-Tone(.0015)))invert=true;
  let bg=Tone(invert?.30:.70);
  bg=invert?max(bg,mid-10):min(bg,mid+10);
  let contrast=invert?light-bg:bg-dark;
  if(contrast<19&&total>900){
     let rare=Tone(invert?.9985:.0015);
     if(abs(rare-bg)>=38)contrast=abs(rare-bg);
  }
  o.bg=bg;o.contrast=contrast;o.invert=invert;
  if(contrast<19)return;
  if(contrast<62&&w>=10&&h>=9){
    const insetX=max(1,min(3,floor(w/12))),insetY=max(1,min(3,floor(h/6)));
    const spread=Tone(.80)-Tone(.20),cutoff=max(17,round(contrast*.63),round(spread*1.4));
    if(total>=340&&grid.rows*grid.cols>1&&!subtleInk(G,W,bx,by,w,h,bg,contrast,spread,invert)){
       if(contrast>30){o.mark=true;o.reason='只检测到底纹或少量浅色笔画，请核对是否为空格。'}
       return;
    }
    let strong=0,weak=0;
    for(let j=insetY;j<h-insetY;j++)for(let i=insetX;i<w-insetX;i++){
       const t=G[(by+j)*W+bx+i],d=invert?t-bg:bg-t;
       if(d>=cutoff)strong++;if(d>=max(15,round(contrast*.53)))weak++;
    }
    if(strong<max(3,floor(h*.32))&&weak<max(7,h*.9)){
      if(weak>=4){o.mark=true;o.reason='浅色痕迹，请确认此格是否有内容。'}
      return;
    }
  }
  let limit=max(12,round(contrast*(o.cs===cols&&cols>1&&w>8*h?.48:.33))),low=max(5,floor(contrast*.11)),range=max(14,floor(contrast*.94)-low);
  let rr=new Int32Array(h),cc=new Int32Array(w),mask=new Uint8Array(total);
  for(let y=0;y<h;y++){
     let start=(by+y)*W+bx;
     for(let x=0;x<w;x++){
       let i=start+x,gray=G[i],score=invert?gray-bg:bg-gray;
       if(score>=limit){mask[y*w+x]=1;rr[y]++;cc[x]++;}
       let value=255-min(255,max(0,Math.trunc((score-low)*255/range)));dst[i]=value;
     }
  }
  let border=min(6,max(1,floor(min(w,h)/7)));
  function edgeFragment(reverse){
     const n=cc.length,other=reverse?-1:1,origin=reverse?n-1:0;
     const span=min(30,max(8,floor(h*.7)));
     if(n<2*span+4||cc[origin]===0||cc[origin]>h*.60)return false;
     for(let k=1;k<=span;k++)if(cc[origin+other*k]>0)return false;
     let otherInk=0;
     for(let k=span+1;k<n;k++)otherInk+=cc[origin+other*k];
     return otherInk>=max(14,h*1.8);
  }
  let dropStart=edgeFragment(false),dropEnd=edgeFragment(true);
  for(let y=0;y<h;y++)for(let x=0;x<w;x++){
    let remove=(x<border||x>=w-border)&&cc[x]>=h*.68;
    remove=remove||(y<border||y>=h-border)&&rr[y]>=w*.71;
    remove=remove||x===0&&dropStart||x===w-1&&dropEnd;if(!remove)continue;
    mask[y*w+x]=0;dst[(by+y)*W+bx+x]=255;
  }
  rr.fill(0); let amount=0,edgeOnly=0;
  for(let y=0;y<h;y++)for(let x=0;x<w;x++)if(mask[y*w+x]!=0){rr[y]++;amount++;if(x===0||x===w-1)edgeOnly++;}
  o.amount=amount;
  if(amount>=5 && w>=12 && h>=11 && (contrast<95||edgeOnly===amount)){
     let center=0;for(let y=2;y<h-2&&center<3;y++)for(let x=2;x<w-2&&center<3;x++)center+=mask[y*w+x];
     if(center<3){o.mark=contrast>=95||amount>=Math.max(20,total*.01);return;}
  }
  if(amount<max(5,total*.0006))return;
  let rowMin=min(4,max(1,floor(w/140))),gap=max(2,min(8,floor(h/11))),first=-1,last=-1;
  let textLeft=w,textRight=-1;
  for(let y=0;y<=h;y++){
    if(y<h&&rr[y]>=rowMin){if(first<0)first=y;last=y;continue;}
    if(first<0||(y<h&&y-last<=gap))continue;
    let left=w,right=-1,pixels=0;
    for(let l=first;l<=last;l++)for(let x=0;x<w;x++)if(mask[l*w+x]>0){left=min(left,x);right=max(right,x);pixels++;}
    let bh=last-first+1,bw=right-left+1;
    let dash=bh<4&&first>h*.20&&last<h*.8&&bw>=max(5,h*.18)&&max(rr[first],rr[last],rr[floor((first+last)/2)])>=bw*.66;
    if(dash){let cy=floor((first+last)/2);bh=min(h,max(6,floor(h*2/3)));first=max(0,min(h-bh,cy-floor(bh/2)));}
    let edgeRun=bh<=h*.28&&bw>w*.78&&(first<=1||last>=h-2)&&(contrast<48||bw>bh*15||pixels<.05*bw*bh);
    if(!edgeRun&&(bh>=4||dash)&&bw>=1&&pixels>=max(5,dash?bw*.7:bh*.85)&&(bw>=2||bh>h*.32)){
       let dx=max(2,floor(bh/4)),dy=max(1,floor(bh/5));
       let rect=[bx+left,by+first,bw,bh],clip=[bx+max(left-dx,0),by+max(first-dy,0),bx+min(w,left+bw+dx),by+min(h,first+bh+dy)];
       const p={rect,clip,pixels,edges:[left,w-1-right,first,h-1-last]};o.pieces.push(p);
       o.inkHeight=max(o.inkHeight,bh);o.weight=max(o.weight,floor(pixels*100/(bw*bh)));
       textLeft=min(textLeft,left);textRight=max(textRight,right);
    }
    first=-1;
  }
  if(o.pieces.length===0&&amount>max(16,total*.012))o.mark=true;
  if(textRight>=textLeft&&o.cs!==cols){
    let diff=textLeft-(w-1-textRight);
    let nearEdge=min(textLeft,w-1-textRight)<=max(3,min(8,floor(w/20)));
    if(abs(diff)>max(6,w*.145)||(nearEdge&&abs(diff)>=max(8,w*.065)))o.align=diff<0?0:2;
  }
 }
 for(let o of Object.values(grouped))one(o);
 return {grouped,dst}
}
function stampPixels(dst,W,rect,thr=152){
 let [x,y,w,h]=rect,stamps=[],start=-1
 for(let i=0;i<=w;i++){
   let ink=false
   if(i<w) for(let j=0;j<h;j++)if(dst[(y+j)*W+x+i]<thr){ink=true;break}
   if(ink){if(start<0)start=i;continue}
   if(start<0)continue
   let up=h-1,bot=0,n=0
   for(let j=0;j<h;j++)for(let k=start;k<i;k++)if(dst[(y+j)*W+x+k]<thr){up=Math.min(up,j);bot=Math.max(bot,j);n++}
   let mask=new Uint8Array(Math.ceil((bot-up+1)*(i-start)/8)),pos=0;
   for(let j=up;j<=bot;j++)for(let k=start;k<i;k++){if(dst[(y+j)*W+x+k]<thr)mask[pos>>3]|=1<<(pos&7);pos++}
   stamps.push([i-start,bot-up+1,bitsToString(mask)].join('/'));start=-1;
 }
 return stamps;
}
const checkDigits=(function(){function extraGlyph(a){
 const word=a.txt;
 if(!/^[+\-]?[0-9]+(?:[.,][0-9]+)*%?$/.test(word)||a.shape.length!==word.length+1||a.shape.length<2)return "";
 let boxes=a.shape.map(k=>k.split('/',2).map(Number));
 let height=Math.max(...boxes.map(k=>k[1]));
 if(height<9)return "";
 let kind="",digits=0,thin=false;
 for(let i=0;i<boxes.length;i++){
   let [w,h]=boxes[i];
   if(i===0&&h<=.32*height&&w>=.36*height&&w>=1.8*h){kind+='-';continue}
   if(h<.43*height&&w<.43*height&&w>=2&&i>0&&i<boxes.length-1){kind+='.';continue}
   if(h<.70*height||w<.21*height||w>height*.97||w<.35*height&&thin)return "";
   thin=w<.35*height;kind+='d';digits++;
 }
 return digits>0?kind:"";
};function extraVerdict(a,b,result){
 let flagged=new Set(result.flags);
 for(let i=0;i<a.length;i++){
   let key=extraGlyph(a[i]);
   if(key&&key===extraGlyph(b[i])&&!result.left.agrees.has(a[i].at)&&!result.right.agrees.has(a[i].at))flagged.add(a[i].at)
 }
 return [...flagged];
};const check=(function(){const audit=(function(){const makeLex=(function(){function features(encoded){
 let ix=encoded.indexOf('/'),iy=encoded.indexOf('/',ix+1),w=+encoded.slice(0,ix),h=+encoded.slice(ix+1,iy),bits=stringToBits(encoded.slice(iy+1));
 if(h<7||w<2||w>h*1.2)return null;
 let cols=6,rows=8,x=new Float64Array(rows*cols),n=0;
 for(let j=0;j<h;j++)for(let i=0;i<w;i++,n++)if(bits[n>>3]&(1<<(n&7))){
  let l=i*cols,r=l+cols,t=j*rows,b=t+rows;
  for(let v=Math.floor(t/h);v*h<b;v++)for(let u=Math.floor(l/w);u*w<r;u++){
   x[v*cols+u]+=(Math.min(b,(v+1)*h)-Math.max(t,v*h))*(Math.min(r,(u+1)*w)-Math.max(l,u*w));
  }
 }
 return {w,h,vec:Uint8Array.from(x,v=>Math.floor(255*v/(w*h)))};
}
return function makeLex(rows,opts={}){
 const {maxdist=.125,window=2,minVotes=3,percent=.8}=opts;
 let table=new Map(),keys=new Set(),assigned=new Map();
 for(let a of rows){
   if(a.txt.length!==a.shape.length||a.weak||/[OoIl]/.test(a.txt))continue;
   for(let i=0;i<a.txt.length;i++){
     let s=a.shape[i];
     if(!table.has(s))table.set(s,[]);
     table.get(s).push({r:a.row,t:a.txt,c:a.txt[i]})
   }
 }
 for(let a of rows)for(let s of a.shape)keys.add(s);
 let feat=new Map();for(let s of keys)feat.set(s,features(s));
 function dist(a,b){
   if(!a||!b||Math.abs(a.w-b.w)>window||Math.abs(a.h-b.h)>window)return false;
   let err=0,limit=Math.floor(maxdist*255*48);
   for(let k=0;k<48;k++){err+=Math.abs(a.vec[k]-b.vec[k]);if(err>limit)return false}
   return true;
 }
 let coverage={};
 for(let s of keys){
   let vals=new Set(),rs=new Set(),chars=new Map(),total=0;
   function count(list){
     for(let mark of list){
       let {r,t,c}=mark,key=c+t;rs.add(r);
       if(!vals.has(key)){vals.add(key);chars.set(c,(chars.get(c)||0)+1);total++;}
     }
   }
   if(table.has(s))count(table.get(s));
   let best=()=>([...chars.entries()].find(([k,n])=>n>=minVotes&&rs.size>=minVotes&&n>=percent*total)||[])[0];
   let win=best()||([...chars.entries()].find(([k,n])=>n>=2&&rs.size>=3&&n*3>=2*total)||[])[0];if(!win&&feat.get(s)&&keys.size<320){
     for(let [k,v] of table)if(s!==k&&dist(feat.get(s),feat.get(k)))count(v);
     win=best();
   }
   if(win)assigned.set(s,win);
 }
 return assigned;
}})();return function auditStamps(rows,opts={}){
 let votes=new Map(),agrees=new Set(),flags=new Set(),complete=0,knownChars=0,seenChars=0,attempts=0;
 let numbers=rows.filter(a=>a.txt&&a.txt.length<=36&&/^[0-9+%.,:/\-OoIl]+$/.test(a.txt)&&/[0-9]/.test(a.txt)&&a.shape&&a.shape.length>0&&a.shape.length<=36);
 let lex=makeLex(numbers,opts);
 for(let a of numbers){
   let same=a.txt.length===a.shape.length,diff=false,all=true;
   attempts++;
   for(let i=0;i<a.shape.length;i++){
      seenChars++;
      let c=lex.get(a.shape[i]);if(!c){all=false;continue}
      knownChars++;
      if(same&&a.txt[i]!==c)diff=true;
   }
   if(all)complete++;if(all&&same&&!diff)agrees.add(a.at);
   if(diff||(!same&&all))flags.add(a.at);
 }
 return {agrees,flags:[...flags],complete,knownChars,seenChars,attempts,lex:lex.size}
}})();return function both(a,b,opts={maxdist:.1}){let left=audit(a,opts),right=audit(b,opts);return {flags:[...new Set([...left.flags,...right.flags])].filter(x=>!left.agrees.has(x)&&!right.agrees.has(x)),left,right}}})();return function audit(a,b,opts){let t=check(a,b,opts);t.flags=extraVerdict(a,b,t);return t}})();
 function ridgeGrid(G,w,h){
 const {min,max,abs,round,floor,ceil}=Math;
 if(min(w,h)<52)return null;
 const hist=new Uint32Array(256);
 const jump=max(1,floor(G.length/33000));
 for(let i=0;i<G.length;i+=jump)hist[G[i]]++;
 let q=0,bg=0;for(;bg<255;bg++)if((q+=hist[bg])>=.56*G.length/jump)break;
 const sign=bg>=134?1:-1;
 function lines(vertical){
  const across=vertical?w:h,along=vertical?h:w,ds=vertical?1:w,dt=vertical?w:1,step=max(1,ceil(along/850)),reach=max(2,min(5,round(min(w,h)/280)));
  const cuts=[],bins=12,lit=new Float32Array(bins),total=new Float32Array(bins);
  let samp=0;
  for(let u=1;u<along-1;u+=step){samp++;total[floor(u*bins/along)]++}
  for(let v=0;v<across;v++){
   let rel=0,solid=0,exact=0,amount=0,depth=0,neg=0,run=0,best=0,gap=0;
   lit.fill(0);
   const dl=(v>=reach?-reach:reach)*ds,dr=(v+reach<across?reach:-reach)*ds;
   for(let u=1;u<along-1;u+=step){
    let k=u*dt+v*ds,z=G[k],l=(G[k+dl]-z)*sign,r=(G[k+dr]-z)*sign,d=min(l,r),f=(l+r)*.5;
    if(d>=1.5&&f>=3){
     rel++;lit[floor(u*bins/along)]++;gap=0;run++;if(run>best)best=run;
     if(d>6||d>=3&&f>=11)solid++;if(d>=2&&d<=13&&l===r)exact++;
    }else if(++gap>4)run=0;
    amount+=min(24,max(-24,f));depth+=max(0,d);if(f< -8)neg++;
   }
   if(rel<samp*.43||neg>samp*.25)continue;
   let broad=0,full=0;
   for(let b=0;b<bins;b++){if(lit[b]>=total[b]*.42)broad++;if(lit[b]>=total[b]*.65)full++}
   let weak=exact>=samp*.61&&rel>=samp*.70;
   if(!weak&&(solid<samp*.41||amount<samp*4.65||rel<samp*.49))continue;
   if(broad<8||(!weak&&full<4&&rel<samp*.61)||best<samp*(rel>=samp*.62?.067:.09))continue;
   const levels=new Int32Array(256);
   for(let u=1;u<along-1;u+=step)levels[G[u*dt+v*ds]]++;
   let band=0,peak=0;
   for(let z=0;z<256;z++){band+=levels[z];if(z>=43)band-=levels[z-43];if(band>peak)peak=band}
   if(peak<.70*samp)continue;
   let score=(rel+solid+amount/22+depth/420)/samp;
   let recent=cuts[cuts.length-1];
   if(recent&&v-recent.last<=2){
    if(recent.score<score){recent.p=v;recent.score=score}
    recent.last=v;
   }else cuts.push({p:v,last:v,score});
  }
  return cuts.map(t=>t.p);
 }
 let ys=lines(false);if(ys.length<4||ys.length>2200)return null;
 let xs=lines(true);if(xs.length<2||xs.length>257)return null;
 let near=(a,size)=>a[0]<=max(11,.12*size)&&a[a.length-1]>=size-1-max(11,.12*size);
 const guessedX=[],guessedY=[];
 if(xs.length<3||!near(ys,h)||!near(xs,w)){
   const solidPaper=hist[bg]*jump>.63*G.length;
   function runsToEdges(axis,vertical){
    let a=0,N=vertical?h:w,D=vertical?w:1,F=vertical?1:w;
    for(let x of axis){
     let z=0;
     for(let t=1;t<=4;t++)if((bg-G[t*D+x*F])*sign>=3&&(bg-G[(N-1-t)*D+x*F])*sign>=3)z++;
     if(z>=2)a++;
    }
    return a>=max(2,axis.length*.6);
   }
   if(xs.length===2&&ys.length<9)return null;
   if(!solidPaper||ys.length<6||!runsToEdges(ys,false)||!runsToEdges(xs,true))return null;
   for(let [a,n,marks] of [[ys,h,guessedY],[xs,w,guessedX]]){
    if(a[0]>5){a.unshift(0);marks.push(0)}
    if(a[a.length-1]<n-6){a.push(n-1);marks.push(n-1)}
   }
 }
 if(xs.length<3||xs.length>257||(ys.length-1)*(xs.length-1)>20000)return null;
 if([xs,ys].some(a=>a.some((v,i)=>i>0&&v-a[i-1]<6)))return null;
 const L=xs[0],T=ys[0],W=xs[xs.length-1]-L+1,H=ys[ys.length-1]-T+1;
 const x=xs.map(v=>v-L),y=ys.map(v=>v-T);x[x.length-1]=W;y[y.length-1]=H;
 return {W,H,L,T,x,y,flat:true,straight:true,ridge:true,stats:{clip:false},edgeGuess:!!(guessedX.length||guessedY.length)};
}
 function recoverGrid(G,w,h,m){
 const {min,max,abs,floor,round,ceil}=Math;
 if(!m||!m.flat||!m.straight||m.title||m.y.length<7||m.x.length<3)return m;
 const {W,H,L,T}=m;
 const gaps=axis=>axis.slice(1).map((v,i)=>v-axis[i]);
 const dy=gaps(m.y),tally=new Map();
 for(let d of dy)tally.set(d,(tally.get(d)||0)+1);
 const candidates=new Set();
 for(let d of tally.keys())for(let i=1;i<=4;i++){
   const t=Math.round(d/i*2)/2;
   if(t>=8&&t<=165)candidates.add(t);
 }
 let best=0,pitch=0;
 for(let p of candidates){
   let good=0,same=0,total=0,dot=0,bad=0,weight=0;
   for(let d of dy){
     let mult=round(d/p),err=abs(d-mult*p);
     if(mult>=1&&mult<=5&&err<=max(1.7,p*.065)){
       good++;same+=mult===1?1:0;total+=mult*mult;dot+=mult*d;bad+=err;weight+=mult;
     }
   }
   if(good<dy.length*.81||same<3&&(dy.length<9||good<dy.length*.95)||!total)continue;
   const score=good*8+same*1.8-.2*weight-.3*bad;
   if(score>best){best=score;pitch=dot/total}
 }
 if(!pitch)return m;
 const x=m.x.slice(),y=m.y.slice(),extraX=[],extraY=[];
 const sample=new Uint32Array(256);
 for(let v=1;v<H-1;v+=max(1,floor(H/180)))for(let u=1;u<W-1;u+=max(1,floor(W/210)))sample[G[(T+v)*w+L+u]]++;
 let paper=0,all=0;for(let i=0;i<256;i++){all+=sample[i];if(sample[i]>sample[paper])paper=i}
 let white=paper>132;
 if(sample[paper]<all*.32)return m;
 const isInk=(z)=>white?paper-z>=52:z-paper>=52;
 const piece=Math.max(1,round(pitch*.10));
 const activity=new Int32Array(H);
 const step=max(1,floor(W/1100));
 for(let v=0;v<H;v++){
   let off=(T+v)*w+L;
   for(let u=1;u<W-1;u+=step)if(isInk(G[off+u]))activity[v]++;
 }
 const xbar=max(2,round(W/step*.008));
 for(let r=0;r<m.y.length-1;r++){
   let a=m.y[r],b=m.y[r+1],size=b-a,n=round(size/pitch);
   if(n<2||n>5||abs(n*pitch-size)>max(2,pitch*.14))continue;
   let points=[];
   for(let j=1;j<n;j++){
     let mid=round(a+size*j/n),at=mid;
     for(let k=mid-piece;k<=mid+piece;k++)if(activity[k]+abs(k-mid)<activity[at]+abs(at-mid))at=k;
     if(activity[at]>max(3,xbar*1.6))break;
     points.push(at)
   }
   if(points.length!==n-1)continue;
   let lines=[a,...points,b],enough=true;
   for(let j=1;j<lines.length;j++){
    let solid=0;for(let v=lines[j-1]+piece;v<lines[j]-piece;v++)if(activity[v]>=xbar)solid++;
    if(solid<max(2,pitch*.20)){enough=false;break}
   }
   if(enough)extraY.push(...points);
 }
 y.push(...extraY);y.sort((a,b)=>a-b);
 const dx=gaps(x),typ=median(dx),lostRows=extraY.length>0;
 if(y.length>=8&&(lostRows||m.edgeGuess||dx.some(d=>d>typ*1.78))){
   const n=y.length-1;
   for(let i=0;i<x.length-1;i++){
    const start=x[i],end=x[i+1],span=end-start,pad=max(1,min(3,floor(pitch*.075)));
    if(span<max(30,pitch*2.15,(extraY.length>=y.length*.23||m.edgeGuess?pitch*2.5:typ*(lostRows?.94:1.73))))continue;
    const votes=new Int32Array(span),left=new Int32Array(span),right=new Int32Array(span);
    let usable=0;
    for(let r=0;r<n;r++){
      let first=span,last=-1;
      const top=y[r]+pad,bt=y[r+1]-pad;
      for(let u=pad;u<span-pad;u++){
       let score=0;
       for(let v=top;v<bt;v++){
        if(isInk(G[(T+v)*w+L+start+u]))score++;
        if(score>=max(1,floor(pitch/24)))break;
       }
       if(score>=max(1,floor(pitch/24))){votes[u]++;if(u<first)first=u;last=u}
      }
      if(last<=first)continue;
      usable++;left[first]++;right[last]++;
    }
    if(usable<max(5,n*.6))continue;
    let gapsFound=[],a=-1,seen=0,tail=usable;
    const minGap=lostRows||m.edgeGuess?max(7,round(pitch*.69),round(span*.022)):max(12,round(pitch*1.06),round(span*.14));
    for(let u=pad;u<span-pad;u++){
     seen+=left[u];tail-=right[u];
     if(votes[u]<max(1,usable*.08)&&seen>=usable*.76&&tail>=usable*.76){
       if(a<0)a=u;
     }else{
       if(a>=0&&u-a>=minGap)gapsFound.push([a,u]);
       a=-1;
     }
    }
    let prev=0;
    for(let [a,b] of gapsFound){
      let cut=round((a+b)/2);
      for(let len of [dx[i-1],dx[i+1]]){
       if(!len||abs(len*2-span)>max(3,len*.06))continue;
       const p=round(span/2);
       if(p>=a+1&&p<=b-1){cut=p;break}
      }
      if(cut-prev>=max(9,pitch*.83)&&span-cut>=max(9,pitch*.83)){
         extraX.push(start+cut);prev=cut;
      }
    }
   }
 }
 if(!extraX.length&&!extraY.length)return m;
 x.push(...extraX);x.sort((a,b)=>a-b);
 if((x.length-1)*(y.length-1)>20000||x.length>257)return m;
 const extend=(old,fresh,tones)=>tones&&fresh.map(pt=>tones[old.indexOf(pt)]);
 return Object.assign({},m,{x,y,extraX,extraY,vx:extend(m.x,x,m.vx),hy:extend(m.y,y,m.hy)});
}
 function locate(G,w,h){
  let m=both(G,w,h);
  if(m&&m.flat&&!m.title&&m.vx&&m.hy){
    const drift=a=>Math.abs(a[0]-a[a.length-1])<5&&a.slice(1,-1).some(z=>Math.abs(z-a[0])>=7);
    if(m.fuzzy||drift(m.vx)||drift(m.hy)){
      const strong=ridgeGrid(G,w,h);
      const contains=(a,b)=>b.length>=a.length&&a.every(v=>b.some(p=>Math.abs(v-p)<=2));
      if(strong&&!strong.edgeGuess&&Math.abs(m.L-strong.L)<=2&&Math.abs(m.T-strong.T)<=2&&contains(m.x,strong.x)&&contains(m.y,strong.y)&&(m.x.length<strong.x.length||m.y.length<strong.y.length||!m.fuzzy))m=strong;
    }
  }
  if(!m)m=ridgeGrid(G,w,h);
  if(!m)m=bound({h:probe(G,w,h,false),v:probe(G,w,h,true)},w,h);
  if(m&&!m.fail)m=recoverGrid(G,w,h,m);
  if(!m||m.fail||m.W<12||m.H<12||!Number.isFinite(m.W*m.H)||m.W*m.H>16000000)return null;
  if((m.x.length-1)*(m.y.length-1)>20000||m.x.length>257)return null;
  return m;
 }
 function regular(X,Y){
  let rows=Y.length-1,cols=X.length-1;
  if(rows<1||cols<1||rows*cols>20000||cols>256||rows>3000)throw Error("请框选一张表格再识别，每张图片最多支持 2 万个单元格。");
  return {X,Y,rows,cols,ids:Array.from({length:rows*cols},(_,i)=>i),merges:[]};
 }
 function byLines(G,m){
  const grid=computeGrid(G,m);
  if(grid.rows*grid.cols>20000||grid.cols>256||!grid.rows||!grid.cols)throw Error("行列数量超出范围，请先框选表格。");
  return grid;
 }
 function portion(G,w,h,m){
  if(!m.straight)return rectify(G,w,h,m);
  if(m.W===w&&m.H===h)return G;
  const out=new Uint8Array(m.W*m.H);
  for(let y=0;y<m.H;y++){let i=(m.T+y)*w+m.L;out.set(G.subarray(i,i+m.W),y*m.W)}
  return out;
 }
 function toGray(rgba){
  let mono=new Uint8Array(rgba.length/4);
  for(let j=0,k=0;j<mono.length;j++,k+=4)mono[j]=(77*rgba[k]+150*rgba[k+1]+29*rgba[k+2]+128)>>8;
  return mono;
 }
 function boxGrid(boxes,w,h){
  if(!boxes.length)throw Error("未定位到文字。请框选表格区域、校正方向，或用“调整行列”划分。");
  const typical=Math.max(6,median(boxes.map(x=>x.b-x.t))),rows=[];
  for(const q of boxes.slice().sort((a,b)=>a.cy-b.cy)){
   let r=rows[rows.length-1];
   if(!r||q.cy-r.mid>Math.max(typical*.47,(q.b-q.t)*.49)){
    rows.push({words:[q],mid:q.cy,top:q.t,bot:q.b});
   }else{
    r.words.push(q);r.mid=median(r.words.map(x=>x.cy));r.top=Math.min(r.top,q.t);r.bot=Math.max(r.bot,q.b);
   }
  }
  if(rows.length>2500)throw Error("检测到的文字行太多，请分区识别。");
  const X=[0,w],Y=[0];
  for(let j=1;j<rows.length;j++){
   const a=rows[j-1],b=rows[j];let y=Math.round(a.bot<b.top?(a.bot+b.top)/2:(a.mid+b.mid)/2);
   if(y-Y[Y.length-1]>=4&&h-y>=4)Y.push(y);
  }
  Y.push(h);
  for(let row of rows)row.words.sort((a,b)=>a.l-b.l);
  function split(a,b,depth){
   if(b-a<typical*.7||depth>18||X.length>=252)return;
   let gap=new Int32Array(b-a+1),filled=new Int32Array(b-a+1),using=0;
   for(let r of rows){
    let end=-1;
    for(let q of r.words){
     if(q.cx<a||q.cx>=b)continue;
     let l=Math.max(a,q.l),right=Math.min(b,q.r);
     if(end>=a&&l-end>=Math.max(2,Math.round(typical*.26))){
      let v=l-end>typical*.72?4:3;gap[end-a]+=v;gap[l-a]-=v;
     }
     filled[l-a]++;filled[right-a]--;end=Math.max(end,right);
    }
    if(end>=0)using++;
   }
   let high=0,low=0,prev=-1,start=0,best=0,s=0,v=0;
   for(let x=0;x<b-a;x++){
    s+=gap[x];v+=filled[x];let score=s-3*v;
    if(score!==prev)start=x;
    if(score>best||score===best&&x-start>high-low){high=x;low=start;best=score}
    prev=score;
   }
   if(best<Math.max(3,Math.min(12,using*.6)))return;
   const cut=a+Math.floor((high+low+1)/2);if(cut<=a+3||cut>=b-3)return;
   X.push(cut);split(a,cut,depth+1);split(cut,b,depth+1);
  }
  split(0,w,0);
  X.sort((a,b)=>a-b);
  return regular(X,Y);
 }
 function components(heat,w,h,W,H,x0=0,y0=0){
  let queue=new Int32Array(w*h),boxes=[],sx=W/w,sy=H/h;
  const move=[-1,1,-w,w,-w-1,-w+1,w-1,w+1];
  for(let i=0;i<heat.length;i++){
   if(!(heat[i]>=.30))continue;
   let l=w,r=0,t=h,b=0,add=1,head=0,total=heat[i];heat[i]=0;queue[0]=i;
   while(head<add){
    let p=queue[head++],x=p%w,y=Math.floor(p/w);l=Math.min(l,x);r=Math.max(r,x);t=Math.min(t,y);b=Math.max(b,y);
    for(let k=0;k<8;k++){
     let j=p+move[k];if(j<0||j>=heat.length||!(heat[j]>=.30)||Math.abs(j%w-x)>1)continue;
     queue[add++]=j;total+=heat[j];heat[j]=0;
    }
   }
   if(add<6||total/add<.49||b-t<2||r-l<1)continue;
   let a=r-l+1,bh=b-t+1,pad=.76*a*bh/(a+bh);
   let left=x0+Math.max(0,Math.floor((l-pad)*sx)),right=x0+Math.min(W,Math.ceil((r+pad+1)*sx));
   let top=y0+Math.max(0,Math.floor((t-pad)*sy)),bottom=y0+Math.min(H,Math.ceil((b+pad+1)*sy));
   if(right-left>=2&&bottom-top>=3)boxes.push({l:left,r:right,t:top,b:bottom,cx:(left+right)/2,cy:(top+bottom)/2});
  }
  return boxes;
 }
 function colorInfo(c,rgba,w,offX,offY){
  if(!rgba||c.w<3||c.h<3)return;
  let near=[],far=[],b=c.bg==null?255:c.bg;
  const pad=Math.max(1,Math.min(5,Math.floor(Math.min(c.w,c.h)/9)));
  const dx=Math.max(1,Math.floor((c.w-2*pad)/22)),dy=Math.max(1,Math.floor((c.h-2*pad)/14));
  for(let j=pad;j<c.h-pad;j+=dy)for(let i=pad;i<c.w-pad;i+=dx){
   const k=((c.top+offY+j)*w+c.left+offX+i)*4,r=rgba[k],g=rgba[k+1],blue=rgba[k+2];
   let contrast=Math.abs(((r*77+g*150+blue*29+128)>>8)-b);
   if(contrast<16)near.push([r,g,blue]);
   else if(contrast>Math.max(45,(c.contrast||0)*.7))far.push([r,g,blue]);
  }
  function tone(v){return [0,1,2].map(i=>median(v.map(t=>t[i])))}
  function hex(rgb){return rgb.map(v=>clamp(0,8*Math.round(v/8),255).toString(16).padStart(2,'0')).join('').toUpperCase()}
  if(near.length>3){
   let rgb=tone(near),spread=Math.max(...rgb)-Math.min(...rgb);
   c.background=spread<14&&b>=231?'FFFFFF':hex(rgb);
  }
  let ink=c.invert?'FFFFFF':'17212B';
  if(far.length>=4){let t=tone(far);if(Math.max(...t)-Math.min(...t)>45)ink=hex(t)}
  c.foreground=ink;
 }
 function exactKey(p,view,W){
  let [x,y,w,h]=p.rect,[l,t,r,b]=p.clip,dx=Math.max(2,Math.floor(h/4)),dy=Math.max(1,Math.floor(h/5)),pw=w+2*dx,ph=h+2*dy;
  if(pw*ph>65536)return "";
  let mask=new Uint8Array(pw*ph);
  for(let v=t;v<b;v++)for(let u=l;u<r;u++)mask[(v-y+dy)*pw+u-x+dx]=255-view[v*W+u];
  return p.column+'/'+w+'/'+h+'/'+bitsToString(mask);
 }
function visualDigits(grouped,dst,W){
 const {floor,ceil,min,max,round}=Math;
 function mark(c,why){c.mark=true;if(!c.reason)c.reason=why}
 function analyze(x,y,w,h,threshold){
   let mask=new Uint8Array((w+2)*(h+2)),stride=w+2;
   let strong=0,upper=0,bottom=0,ys=[];
   for(let j=0;j<h;j++){
     let sx=0,ink=0,count=0;
     for(let i=0;i<w;i++){
       if(dst[(y+j)*W+x+i]<threshold){
        mask[(j+1)*stride+i+1]=1;strong++;sx+=i;ink++;count++;
       }
     }
     if(ink)ys[j]=sx/ink;
     if(j<h*.17)upper=max(upper,count/w);
     if(j>=h*.84)bottom=max(bottom,count/w);
   }
   function flood(idx){
    let todo=[idx],n=0,sum=0;mask[idx]=2;
    for(let ri=0;ri<todo.length;ri++){
      let k=todo[ri],i=k%stride,j=floor(k/stride);n++;sum+=j;
      if(i&&!mask[k-1]){mask[k-1]=2;todo.push(k-1)}
      if(i+1<stride&&!mask[k+1]){mask[k+1]=2;todo.push(k+1)}
      if(j&&!mask[k-stride]){mask[k-stride]=2;todo.push(k-stride)}
      if(j+1<h+2&&!mask[k+stride]){mask[k+stride]=2;todo.push(k+stride)}
    }
    return [n,sum/n/h]
   }
   flood(0);
   let holes=[];
   for(let k=0;k<mask.length;k++)if(!mask[k]){let [n,v]=flood(k);if(n>=max(3,w*h*.018))holes.push(v)}
   const centers=ys.slice(ceil(h*.22),floor(h*.80)).filter(Number.isFinite);
   const shift=centers.length?(max(...centers)-min(...centers))/w:1;
   return {holes,upper,bottom,shift,density:strong/(w*h)};
 }
 function bounds(rect,threshold){
   let [x,y,w,h]=rect,ans=[],start=-1,top=h,bot=-1;
   for(let j=0;j<=w;j++){
    let found=false;
    if(j<w)for(let i=0;i<h;i++)if(dst[(i+y)*W+j+x]<threshold){
     found=true;if(start<0)start=j;top=min(top,i);bot=max(bot,i);
    }
    if(!found&&start>=0){
      ans.push([x+start,y+top,j-start,bot-top+1]);top=h;bot=-1;start=-1;
    }
   }
   return ans
 }
 function inconsistent(ch,a,b){
    let n=a.holes.length;
    if(n!==b.holes.length||a.density<.07||b.density>.81)return false;
    if(n>2)return false;
    if(ch==='8')return n!==2;
    if(ch==='6'||ch==='9'||ch==='0'){
      if(n!==1)return true;
      const cy=(a.holes[0]+b.holes[0])*.5;
      if(ch==='6')return cy<.565;
      if(ch==='9')return cy>.48;
      return cy<.34||cy>.67;
    }
    if(n&&ch!=='4')return true;
    if(ch==='7'&&a.shift<.15&&b.shift<.15&&a.bottom>.70&&a.upper<.78&&b.upper<.80)return true;
    if(ch==='1'&&a.shift>.26&&b.shift>.25&&a.bottom<.5&&a.upper>.80)return true;
    return false;
 }
 let budget=1600000;
 for(let c of Object.values(grouped)){
  if(!c.value||c.pieces.length!==1)continue;
  let p=c.pieces[0],v=c.value,clean=v.replace(/\s/g,'');
  if(!/[0-9]/.test(clean)||!/^[-+0-9:,.\/%]+$/.test(clean)||clean.length>36)continue;
  if(/^\d{4}[-/]\d{1,2}[-/]\d{3,4}:\d{2}/.test(v)||/\d{4}[-/]\d{1,2}[-/]\d{1,2}\s+\d{3,4}$/.test(v))mark(c,'日期和时间之间可能漏了空格或冒号。');
  let [x,y,w,h]=p.rect;
  if(h<11||h>115||w*h>74000)continue;
  budget-=w*h;if(budget<0)break;
  const a=bounds(p.rect,142),b=bounds(p.rect,194);
  if(a.length!==clean.length||b.length!==clean.length){
    if(a.length===b.length&&a.length+1===clean.length&&!clean.includes('%'))mark(c,'数字数量与原图的笔画分组不一致，请核对。');
    continue;
  }
  for(let i=0;i<clean.length;i++){
    if(!/\d/.test(clean[i]))continue;
    let [x1,y1,w1,h1]=a[i],[x2,y2,w2,h2]=b[i];
    if(h1<11||w1<3||h1<h*.65||w1>h1*.98||w2*h2>6400)continue;
    if(inconsistent(clean[i],analyze(...a[i],142),analyze(...b[i],194))){
      mark(c,'数字轮廓与识别结果可能不符，请核对第 '+(i+1)+' 个非空字符。');break;
    }
  }
 }
}
 function verifyNumbers(grouped,dst,W){
  visualDigits(grouped,dst,W);
  let a=[],b=[],budget=3500000;
  for(let c of Object.values(grouped)){
   if(c.pieces.length!==1||!c.value)continue;
   let p=c.pieces[0],v=c.value.replace(/ /g,'');
   if(v.length>36||!/[0-9]/.test(v)||!/^[0-9+%.,:/\-OoIl]+$/.test(v)||p.rect[3]<9)continue;
   if(p.rect[2]*p.rect[3]>72000)continue;
   budget-=p.rect[2]*p.rect[3];if(budget<0||a.length>=3000)break;
   for(let type of [152,192]){
    let shape=stampPixels(dst,W,p.rect,type);
    (type===152?a:b).push({row:c.r,col:c.c,txt:v,at:c.ref,shape,weak:p.disputed||p.mean<.94||p.low<.75});
   }
  }
  if(a.length>=3)for(let code of checkDigits(a,b).flags){if(grouped[code]){grouped[code].mark=true;grouped[code].reason=grouped[code].reason||"数字、正负号或小数点与图中其他同形字符不一致。"}}
 }
 return {toGray,locate,portion,byLines,regular,boxGrid,components,colorInfo,readcells,exactKey,verifyNumbers};
}
function Recognition(shared,seg){
 'use strict';
 const {clamp,b64,colorWarp}=shared;
 const simdModule=[0,97,115,109,1,0,0,0,1,4,1,96,0,0,3,2,1,0,10,30,1,28,0,65,0,253,15,253,12,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,253,186,1,26,11];
 function accel(){try{return WebAssembly.validate(new Uint8Array(simdModule))}catch(e){return false}}
 const wait=ms=>new Promise(r=>setTimeout(r,ms));
 function buildRuntime(ort,files){
  const gpuFree=!!files.fast&&accel();
  const binary=b64(files.wasm);files.wasm=null;
  let url=URL.createObjectURL(new Blob([binary],{type:'application/wasm'}));
  const labels=[''].concat(new TextDecoder('utf-8').decode(b64(files.chars)).replace(/\r/g,'').replace(/\n$/,'').split('\n'));
  labels.push(' ');
  ort.env.wasm.numThreads=1;ort.env.wasm.proxy=false;ort.env.wasm.simd=gpuFree;ort.env.wasm.initTimeout=0;
  ort.env.wasm.wasmPaths={'ort-wasm.wasm':url,'ort-wasm-simd.wasm':url};
  ort.env.logLevel='error';
  let models={};
  async function session(key){
   if(!models[key]){
    let data=b64(files[key]);
    models[key]=await ort.InferenceSession.create(data,{executionProviders:['wasm'],graphOptimizationLevel:'all',executionMode:'sequential',enableCpuMemArena:false,enableMemPattern:false});
    files[key]=null;
    if(url){URL.revokeObjectURL(url);url=null}
   }
   return models[key];
  }
  async function inference(key,values,n,h,w,take){
   const net=await session(key),input=new ort.Tensor('float32',values,[n,3,h,w]);
   let result;
   try{
    result=await net.run({[net.inputNames[0]]:input});
    return take(result,net.outputNames);
   }finally{
    if(typeof input.dispose==='function')input.dispose();
    if(result)for(const k in result)if(result[k]&&typeof result[k].dispose==='function')result[k].dispose();
   }
  }
  return {accel:gpuFree,labels,session,inference,release:()=>{if(url)URL.revokeObjectURL(url);for(let k in models)models[k].release().catch(()=>{});models={}}};
 }
 function decode(s){
  let t=String(s||'').trim().replace(/[０-９]/g,c=>String.fromCharCode(c.charCodeAt(0)-65248)).replace(/．/g,'.');
  if(/^[+\-￥¥$]?\s*\d[\d.,，\s]*%?$/.test(t))t=t.replace(/(\d)\s*([.,，])\s*(?=\d)/g,'$1$2').replace(/，/g,',');
  if(/^\d{4}\s*[-/]/.test(t))t=t.replace(/(\d)\s*([\-\/:：])\s*(?=\d)/g,'$1$2').replace(/：/g,':').replace(/\s+/g,' ');
  if(/^\d{4}\s*[-/]/.test(t)){
   const parts=/^(\d{4}[-/]\d{1,2}[-/])(\d{3,4})(:\d{2}(?::\d{2})?)$/.exec(t);
   if(parts){
     const ways=[];
     for(let i=1;i<=2;i++){
       const d=parts[2].slice(0,i),hr=parts[2].slice(i);
       if(+d>=1&&+d<=31&&hr&&hr.length<=2&&+hr<24)ways.push(parts[1]+d+' '+hr+parts[3]);
     }
     if(ways.length===1)t=ways[0];
   }
  }
  return t;
 }
 function ctc(scores,ids,labels,index,n){
  if(ids.length!==scores.length||ids.length%n)throw Error("识别模型返回的长度异常。");
  let len=ids.length/n,prior=0,t='',low=1,sum=0,count=0;
  for(let j=index*len;j<(index+1)*len;j++){
   let id=Number(ids[j]);if(id>0&&id<labels.length&&id!==prior){
    let prob=scores[j];t+=labels[id];sum+=prob;count++;low=Math.min(low,prob);
   }
   prior=id;
  }
  return {text:decode(t),mean:count?sum/count:0,low:count?low:0};
 }
 function pixelPlan(start,width,pix,limitA,limitB,dimension){
  const a=new Int32Array(pix),b=new Int32Array(pix),k=new Float32Array(pix),inside=new Uint8Array(pix);
  for(let i=0;i<pix;i++){
   const x=start+(i+.5)*width/pix-.5,v=Math.floor(x);
   a[i]=clamp(0,v,dimension-1);b[i]=clamp(0,v+1,dimension-1);k[i]=x-v;
   inside[i]=Math.floor(x+.5)>=limitA&&Math.floor(x+.5)<limitB?1:0;
  }
  return {a,b,k,inside};
 }
 function extract(buf,W,H,area,clip,output,offset,w,h,stride,strong,detector,negative){
  const [left,top,width,height]=area;
  const ax=pixelPlan(left,width,w,clip[0],clip[2],W),ay=pixelPlan(top,height,h,clip[1],clip[3],H),size=stride*h;
  for(let y=0;y<h;y++){
   let p=ay.a[y]*W,q=ay.b[y]*W,fy=ay.k[y],row=offset+y*stride;
   for(let x=0;x<w;x++){
    let ix=row+x,l=ax.a[x],r=ax.b[x],fx=ax.k[x];
    let v=((1-fx)*buf[p+l]+fx*buf[p+r])*(1-fy)+((1-fx)*buf[q+l]+fx*buf[q+r])*fy;
    if(negative)v=255-v;
    if(detector){
     output[ix]=(v-123.675)/58.395;output[ix+size]=(v-116.28)/57.12;output[ix+size*2]=(v-103.53)/57.375;
    }else{
     if(strong)v=clamp(0,1.4*(v-145)+145,255);
     let f=ax.inside[x]&&ay.inside[y]?(v-127.5)/127.5:1;
     output[ix]=output[ix+size]=output[ix+size*2]=f;
    }
   }
  }
 }
 async function detect(G,w,h,model,tick){
  let dark=0;for(let i=0;i<G.length;i+=7)if(G[i]<116)dark++;
  const nx=Math.min(4,Math.ceil(w/1350)),ny=Math.min(5,Math.ceil(h/1300)),results=[];
  await tick('正在载入文字定位模型',10);await model.session('det');
  for(let r=0;r<ny;r++)for(let c=0;c<nx;c++){
   await tick('正在定位无框表格中的文字',11+Math.floor((r*nx+c)*17/(nx*ny)));
   const a=Math.floor(c*w/nx),b=Math.floor((c+1)*w/nx),t=Math.floor(r*h/ny),d=Math.floor((r+1)*h/ny);
   let x0=Math.max(0,a-160),y0=Math.max(0,t-72),W=Math.min(w,b+160)-x0,H=Math.min(h,d+72)-y0;
   let k=Math.min(1.6,1280/Math.max(W,H),Math.sqrt(780000/(W*H)));
   let tw=Math.max(32,Math.round(W*k/32)*32),th=Math.max(32,Math.round(H*k/32)*32);
   let inp=new Float32Array(tw*th*3);
   extract(G,w,h,[x0,y0,W,H],[x0,y0,x0+W,y0+H],inp,0,tw,th,tw,false,true,dark*7>G.length*.58);
   const found=await model.inference('det',inp,1,th,tw,(out,names)=>{
    const m=out[names[0]],dims=m.dims,ow=dims[dims.length-1],oh=dims[dims.length-2];
    if(!ow||!oh||m.data.length!==ow*oh)throw Error('文字定位模型输出异常。');
    return seg.components(m.data,ow,oh,W,H,x0,y0);
   });
   for(const v of found){
    if(v.cx<a||v.cx>=b||v.cy<t||v.cy>=d)continue;
    let match=results.findIndex(z=>Math.abs(z.cy-v.cy)<Math.min(z.b-z.t,v.b-v.t)*.42&&Math.min(z.r,v.r)-Math.max(z.l,v.l)>Math.min(z.r-z.l,v.r-v.l)*.68);
    if(match<0)results.push(v);else if(v.r-v.l>results[match].r-results[match].l)results[match]=v;
   }
   await wait(22);
  }
  return results;
 }
function repairNumberText(roots,view,W){
 const {abs,round,max,min,floor}=Math;
 const columns=new Map(),neighbours=[];
 for(const c of roots){
   if(c.cs!==1||c.rs!==1||!c.value||c.pieces.length!==1)continue;
   if(!columns.has(c.c))columns.set(c.c,[]);
   columns.get(c.c).push(c);
   if(/^[-+]?[0-9][0-9,]*(?:\.\d+)?%?$/.test(c.value))neighbours[c.r]=(neighbours[c.r]||0)+1;
 }
 const picture=p=>{
    let [x,y,w,h]=p.rect;
    if(h<6||w<3||w>h*.87||w<h*.26||h>170)return null;
    let a=new Float32Array(8*12),n=0,side=0,core=0,mass=0;
    for(let j=0;j<12;j++)for(let i=0;i<8;i++){
      let fy=min(h-1,floor((j+.5)*h/12)),fx=min(w-1,floor((i+.5)*w/8)),v=1-view[(y+fy)*W+x+fx]/255;
      a[n++]=v;mass+=v;
      if(j>=4&&j<=7){
        if(i===3||i===4)core+=v;
        else if(i<2||i>5)side+=v;
      }
    }
    if(core>4.5||side<3||mass<9||mass>69)return null;
    return {a,w,h};
 };
 const close=(q,ref)=>{
   if(!ref||abs(q.h-ref.h)>max(2,ref.h*.17)||abs(q.w-ref.w)>max(2,ref.w*.24))return false;
   let err=0;for(let i=0;i<q.a.length;i++)err+=abs(q.a[i]-ref.a[i]);
   return err/q.a.length<.24;
 };
 for(const col of columns.values()){
   if(col.length<4)continue;
   const header=col[0].value;
   const labels=/组别|组名|项目|等级|类别|标记|名称|货号|型号|代码|编码|姓名|尺码|标识|区域|分类|班级|血型|车牌|序列|字母/;
   if(labels.test(header))continue;
   const digits=col.filter(c=>/^[-+]?\d[\d.,]*%?$/.test(c.value));
   const ambig=col.filter(c=>/^[oOＯｏ]$/.test(c.value));
   if(!ambig.length||digits.length+ambig.length<col.length-1)continue;
   let refs=digits.filter(c=>c.value==='0').slice(0,48).map(c=>picture(c.pieces[0])).filter(Boolean);
   for(let c of ambig){
      let p=c.pieces[0],sig=picture(p);
      let numeric=digits.length>=2&&neighbours[c.r]>=2;
      let matches=sig&&refs.some(r=>close(sig,r));
      let evidence=(p.variants||[]).includes('0');
      if(numeric&&sig&&(matches||evidence&&digits.length>=col.length*.55)){
         c.value='0';c.mark=true;c.reason='原结果为“'+p.text+'”。根据同列数字和字形改成 0，请确认。';
      }else if(numeric||evidence||neighbours[c.r]>=2&&ambig.length>=3){
         c.mark=true;c.reason='可能是字母或数字 0，请对照原图。';
      }
   }
 }
}
 async function readText(view,W,H,grouped,model,tick,careful){
  let lines=[],seen=new Map(),room=2400000,duplicates=[];
  for(let c of Object.values(grouped))for(let p of c.pieces){
   p.column=c.c;
   let key=room>0?seg.exactKey(p,view,W):'';
   if(key&&seen.has(key)){let first=seen.get(key);first.copies=(first.copies||1)+1;p.representative=first;duplicates.push([p,first])}
   else{lines.push(p);if(key){seen.set(key,p);room-=key.length}}
  }
  seen.clear();
  if(!lines.length)return;
  if(lines.length>12000)throw Error("文字行过多，请分区识别。");
  await tick('正在载入离线识别模型',29);
  await model.session('rec');
  async function pass(batch,retry,from,to){
   for(let p of batch){
    let [x,y,w,h]=p.rect,dy=Math.max(1,Math.round(h*(retry?.275:.17))),dx=Math.max(2,Math.round(h*(retry?.275:.17)*.95));
    p.area=[x-dx,y-dy,w+2*dx,h+2*dy];
    p.px=clamp(24,Math.ceil(p.area[2]*48/p.area[3]),1536);
   }
   batch.sort((a,b)=>a.px-b.px);
   for(let i=0;i<batch.length;){
    let n=1;
    while(n<5&&i+n<batch.length&&batch[i+n].px<batch[i].px*1.38+16&&batch[i+n].px*(n+1)<1100)n++;
    const width=Math.max(40,Math.ceil(batch[i+n-1].px/8)*8);
    let values=new Float32Array(n*3*48*width);
    for(let b=0;b<n;b++){let p=batch[i+b];extract(view,W,H,p.area,p.clip,values,b*width*48*3,p.px,48,width,retry,false,false)}
    await tick((retry?'正在复核文字':'正在识别文字')+'   '+(i+n)+' / '+batch.length,Math.round(from+(to-from)*i/batch.length));
    await model.inference('rec',values,n,48,width,out=>{
     if(!out.scores||!out.ids)throw Error('缺少文字识别输出。');
     for(let b=0;b<n;b++){
      let p=batch[i+b],v=ctc(out.scores.data,out.ids.data,model.labels,b,n);
      if(!retry)p.readings=[v];else p.readings.push(v);
      if(retry&&v.text!==p.text){p.disputed=true;p.variants=[p.text,v.text]}
      if(!retry||v.text&&(!p.text||v.mean>p.mean+.008||v.low>p.low+.18&&v.mean>p.mean-.015))Object.assign(p,v);
     }
    });
    i+=n;await wait(20);
   }
  }
  await pass(lines,false,30,66);
  const retry=lines.filter(p=>(careful||!p.text||p.low<.83||p.mean<.95||p.copies>=2||/^[oOＯｏ]$/.test(p.text)||p.rect[3]<=11||/^[-+.0-9¥￥,/: %]+$/.test(p.text))&&p.rect[3]>=4&&p.px<1536);
  if(retry.length)await pass(retry,true,67,90);
  // Re-read uncertain words at several horizontal scales. Never synthesize replacement characters.
  const profiles=new Map();
  for(const c of Object.values(grouped)){
    if(c.cs!==1||c.pieces.length!==1)continue;
    let p=c.pieces[0],q=p.representative||p,word=q.text||'';
    if(!word)continue;
    let counts=profiles.get(c.c)||[0,0];
    counts[0]++;if(/^[\u3400-\u9fff]{2,}$/.test(word))counts[1]++;
    profiles.set(c.c,counts);
  }
  function looksMixed(s){return /[a-zA-Z0-9]/.test(s)&&/[\u3400-\u9fff]/.test(s)}
  function expectedHan(p){
    const stats=profiles.get(p.column);
    return stats&&stats[1]>=3&&stats[1]>=stats[0]*.7;
  }
  let ambiguous=lines.filter(p=>p.text&&p.text.length<=22&&p.rect[3]>=6&&p.px<800&&
   (p.low<.70||p.mean<.90||p.disputed||expectedHan(p)&&looksMixed(p.text))&&
   /[\u3400-\u9fff]/.test(p.text));
  ambiguous.sort((p,q)=>p.mean-q.mean);
  ambiguous=ambiguous.slice(0,Math.min(160,Math.max(15,Math.ceil(lines.length*.23))));
  if(ambiguous.length){
    const factors=[[.10,1.23,.12,0],[.39,1,.38,1],[.18,.86,.28,-1],[.23,1.13,.54,2]];
    for(let t=0;t<factors.length;t++){
      await tick('正在比对易混淆的字形',91+t);
      let [vf,hf,pad,quality]=factors[t];
      for(let p of ambiguous){
       const [x,y,w,h]=p.rect,mx=Math.max(1,Math.round(h*pad)),my=Math.max(1,Math.round(h*vf));
       p.triedWidth=Math.min(1024,Math.max(24,Math.ceil(48*hf*(w+2*mx)/(h+2*my))));
       p.crop=[x-mx,y-my,w+2*mx,h+2*my];
      }
      ambiguous.sort((a,b)=>a.triedWidth-b.triedWidth);
      for(let i=0;i<ambiguous.length;){
       let n=1;while(n<4&&i+n<ambiguous.length&&ambiguous[i+n].triedWidth*(n+1)<1060)n++;
       const stride=Math.max(40,Math.ceil(ambiguous[i+n-1].triedWidth/8)*8);
       const values=new Float32Array(n*3*48*stride);
       for(let j=0;j<n;j++){
        const p=ambiguous[i+j],off=j*48*stride*3,size=stride*48;
        extract(view,W,H,p.crop,p.clip,values,off,p.triedWidth,48,stride,quality===1,false,false);
        if(quality===2||quality===-1){
          const f=values.slice(off,off+size);
          for(let r=1;r<47;r++)for(let k=1;k<p.triedWidth-1;k++){
            const idx=r*stride+k,z=f[idx],u=quality===2?Math.min(z,f[idx-1],f[idx+1],f[idx-stride],f[idx+stride]):Math.max(z,f[idx-1],f[idx+1],f[idx-stride],f[idx+stride]);
            let q=.60*z+.40*u;
            values[off+idx]=values[off+size+idx]=values[off+size*2+idx]=q;
          }
        }
       }
       await model.inference('rec',values,n,48,stride,out=>{
          for(let j=0;j<n;j++){
            const p=ambiguous[i+j],v=ctc(out.scores.data,out.ids.data,model.labels,j,n);
            if(v.text)p.readings.push(v);
          }
       });
       i+=n;
       await wait(8);
      }
    }
    for(let p of ambiguous){
      const seenWords=new Map();
      for(const v of p.readings){
        let item=seenWords.get(v.text)||{score:0,best:v,n:0};
        item.n++;
        if(v.mean>item.best.mean)item.best=v;
        item.score+=Math.max(.04,(v.mean-.41)*.74+(v.low-.22)*.28);
        seenWords.set(v.text,item);
      }
      const normal=expectedHan(p);
      for(let it of seenWords.values()){
        let v=it.best;
        if(normal&&looksMixed(v.text))it.score*=.51;
        if(normal&&/^[\u3400-\u9fff]{2,}$/.test(v.text)&&v.low>.5)it.score+=.4;
        if(v.mean>=.98&&v.low>=.89)it.score+=.20;
      }
      const list=Array.from(seenWords.values()).sort((a,b)=>b.score-a.score),win=list[0];
      const orig=seenWords.get(p.text);
      if(win&&orig&&win!==orig&&win.best.mean>=.72&&win.best.low>=.50&&
        (win.n>=2&&win.score>orig.score+.1||win.best.mean>.955&&win.best.mean>p.mean+.16)){
        Object.assign(p,win.best);p.disputed=true;
      }
      if(list.length>1){
        p.other=list.filter(z=>z.best.text!==p.text&&z.best.mean>=.36).slice(0,3).map(z=>z.best.text);
        if(list[1].score>.4*win.score||p.other.length&&p.low<.75)p.disputed=true;
      }
    }
  }
  for(let [dst,src] of duplicates){
   dst.text=src.text;dst.mean=src.mean;dst.low=src.low;dst.disputed=src.disputed;dst.px=src.px;dst.variants=src.variants;dst.other=src.other;
  }
 }

 function pageRows(boxes,w,h,forceLines){
   if(!boxes.length)return seg.regular([0,w],[0,h]);
   let layout=seg.boxGrid(boxes,w,h);
   if(layout.cols>1){
     let counts=Array.from({length:layout.rows},()=>new Set());
     for(let v of boxes){
       let r=layout.Y.findIndex(y=>y>v.cy)-1,c=layout.X.findIndex(x=>x>v.cx)-1;
       if(counts[r]&&c>=0)counts[r].add(c);
     }
     const multi=counts.filter(s=>s.size>1).length,common=counts.filter(s=>s.size>=Math.max(2,layout.cols*.55)).length;
     if(forceLines||multi<Math.max(2,layout.rows*.44)||common<layout.rows*.4)layout=seg.regular([0,w],layout.Y);
   }
   return layout;
 }
 function splitLongLines(grouped,view,W){
   for(const c of Object.values(grouped)){
    let parts=[];
    for(let p of c.pieces){
      const [x,y,w,h]=p.rect;
      if(w<Math.max(200,h*31)){parts.push(p);continue}
      const black=new Float32Array(w);
      for(let k=0;k<w;k++)for(let j=y;j<y+h;j++)black[k]+=Math.max(0,185-view[j*W+x+k])/185;
      let start=0,first=true;
      while(start<w){
        let stop=w;
        if(w-start>h*29){
          const center=Math.min(w-Math.ceil(h*5),start+Math.round(h*22));
          let best=Infinity;
          for(let i=Math.max(start+1,center-Math.round(h*5));i<Math.min(w-1,center+Math.round(h*4));i++){
            let cost=black[i]+.55*(black[i-1]+black[i+1])+Math.abs(i-center)/h*.065;
            if(cost<best){stop=i;best=cost}
          }
        }
        let a=start,z=stop;
        while(a<z&&black[a]<.1)a++;
        while(z>a&&black[z-1]<.1)z--;
        if(z>a){
          const v={rect:[x+a,y,z-a,h],clip:[first?p.clip[0]:x+start,p.clip[1],stop===w?p.clip[2]:x+stop,p.clip[3]],continued:!first,spaceBefore:a-start>=h*.20};
          if(stop<w&&black[stop]>.5){c.mark=true;c.reason='长行分段处可能有错字，请核对。'}
          parts.push(v);first=false;
        }
        start=stop;
      }
    }
    c.pieces=parts;
   }
 }
 function combinedText(c){
   let text='';
   for(let v of c.pieces){
     if(!v.text)continue;
     let glue=v.continued?(v.spaceBefore&&/[a-zA-Z0-9]$/.test(text)&&/^[a-zA-Z0-9]/.test(v.text)?' ':''):'\n';
     text+=(text?glue:'')+v.text;
   }
   return text;
 }
 function physicalLines(c){
   let lines=[];
   for(let p of c.pieces){
     if(!p.text)continue;
     if(!p.continued||!lines.length)lines.push([]);
     lines[lines.length-1].push(p);
   }
   return lines.map(pieces=>({v:combinedText({pieces}),box:actualBox({pieces})}));
 }
 function actualBox(c){
   if(!c.pieces.length)return null;
   let x=Infinity,y=Infinity,r=0,b=0;
   for(let p of c.pieces){let a=p.rect;x=Math.min(x,a[0]);y=Math.min(y,a[1]);r=Math.max(r,a[0]+a[2]);b=Math.max(b,a[1]+a[3])}
   return [x,y,r-x,b-y];
 }
 async function margins(G,job,m,model,tick){
   const {w,h,rgba}=job;
   let top=m.T,bottom=m.T+m.H;
   if(!m.straight&&m.q){top=Math.floor(Math.min(...m.q.map(p=>p[1])));bottom=Math.ceil(Math.max(...m.q.map(p=>p[1])))}
   async function zone(lo,hi){
     const y=Math.max(0,lo),end=Math.min(h,hi),n=end-y;
     if(!(n>=18))return [];
     let evidence=0;
     for(let j=y+1;j<end-1&&evidence<6;j++){
      let k=j*w,cnt=0;
      for(let i=2;i<w-2;i+=2){
       if(Math.abs(G[k+i]-G[k+i-2])>=44&&++cnt>=4){evidence++;break}
      }
     }
     if(evidence<3)return [];
     const crop=rgba.slice(y*w*4,end*w*4);
     try{
      const data=await run({kind:'margin',w,h:n,rgba:crop},model,async()=>tick('正在读取表格外的文字',98));
      let lines=[];
      for(const row of data.book.cells)for(const c of row){
       if(!c||!c.v.trim())continue;
       let a=c.contentBox||c.box;
       lines.push({...c,imageWidth:w,flowRows:c.flowRows&&c.flowRows.map(z=>({v:z.v,box:[z.box[0],z.box[1]+y,z.box[2],z.box[3]]})),contentBox:[a[0],a[1]+y,a[2],a[3]]});
      }
      return lines;
     }catch(e){
       if(String(e.message)==='CANCELED')throw e;
       return null;
     }
   }
   let a=await zone(0,top-2),b=await zone(bottom+2,h);
   return {beforeLines:a||[],afterLines:b||[],extraWarning:!a||!b};
 }

 async function run(job,model,tick){
  let {w,h,rgba,kind,manual,careful}=job;
  if(!w||!h||w*h>16000000||rgba.length!==w*h*4)throw Error('图片尺寸异常，请换一张截图。');
  await tick("正在读取图片",3);
  const G=seg.toGray(rgba);
  let m,F=G,layout,format="自动分格",ruled=true,warped=null,offsetX=0,offsetY=0;
  let W=w,H=h;
  if(kind==='auto'||kind==='document'){
   await tick('正在寻找表格线和四角',7);
   m=seg.locate(G,w,h);
   if(m){
    W=m.W;H=m.H;F=seg.portion(G,w,h,m);layout=seg.byLines(F,m);
    if(m.straight){offsetX=m.L;offsetY=m.T;format=m.flat?'截图分格':'有框表格'}
    else{await tick("正在校正表格透视",13);warped=colorWarp(rgba,w,h,m);format='已校正透视'}
   }
  }
  if(kind==='single'){layout=seg.regular([0,w],[0,h]);format="单格复核"}
  if(kind==='manual'){
   let {X,Y,merge}=manual;
   layout=seg.regular(X,Y);
   if(manual.ids&&manual.ids.length===layout.rows)layout.ids=[].concat(...manual.ids);
   else if(merge)layout=seg.byLines(G,{W:w,H:h,x:X,y:Y,flat:true,stats:{clip:false}});
   format='手动分格';
  }
  if(!layout){
   let words=await detect(G,w,h,model,tick);
   layout=kind==='document'||kind==='margin'||kind==='prose'?pageRows(words,w,h,kind!=='document'):seg.boxGrid(words,w,h);format=layout.cols===1?'按段落识别':'按文字排列';ruled=false;
  }
  await tick("正在提取单元格",28);
  const {grouped,dst}=seg.readcells(F,W,H,layout);
  if(kind!=='single')splitLongLines(grouped,dst,W);
  const inferred=m?((m.extraX||[]).length+(m.extraY||[]).length):0;
  if(inferred)format='补全分隔线 '+inferred+' 处';
  let roots=Object.values(grouped);
  for(let c of roots){
   seg.colorInfo(c,warped||rgba,warped?W:w,offsetX,offsetY);
   if(m&&((m.stats.clip&&c.c===0&&c.cs===1)||(m.title&&c.r===0)))c.mark=true;
   if(m&&((c.r===0&&m.extraX&&m.extraX.includes(c.left))||(c.c===0&&m.extraY&&m.extraY.includes(c.top))||(m.edgeGuess&&c.c===0&&c.r===0))){
    c.mark=true;c.reason='图片里有断线，请核对补出的分隔位置。如有偏差可点“调整行列”。';
   }
  }
  await readText(dst,W,H,grouped,model,tick,careful);
  await tick('正在核对金额与日期',97);
  for(let c of roots){
   c.value=combinedText(c);
   if(c.pieces.some(p=>!p.text||p.mean<.89||p.low<.60||p.disputed||p.px>=1536||p.rect[3]<8)){
    c.mark=true;
    c.reason=c.reason||(c.pieces.some(p=>p.disputed)?'两次识别结果不同，请对照原图。':c.pieces.some(p=>p.rect[3]<8)?'原图文字过小，建议换用原始截图。':'文字或符号不够清晰，请对照原图。');
   }
   if(c.mark&&c.pieces.length===1&&c.pieces[0].other&&c.pieces[0].other.length){
    c.reason=(c.reason||'请核对。')+' 其他读法为 '+c.pieces[0].other.join('、')+'。';
   }
   const repeated=c.pieces.find(p=>p.copies>=5);
   if(repeated){c.mark=true;c.reason=c.reason||('同列有 '+repeated.copies+' 处相同图形，请核对这组重复内容。')}
  }
  if(kind!=='single'&&kind!=='margin'&&kind!=='prose'&&(ruled||layout.cols>1)){repairNumberText(roots,dst,W);seg.verifyNumbers(grouped,dst,W)}
  const {rows,cols,X,Y}=layout;
  let cells=Array.from({length:rows},()=>Array(cols).fill(null)),rt=Array(rows).fill(0),ct=Array(cols).fill(0);
  let nr=Array(rows).fill(0),nc=Array(cols).fill(0);
  for(let c of roots)if(c.rs===1&&c.cs===1){nr[c.r]++;nc[c.c]++;if(c.value){rt[c.r]++;ct[c.c]++}}
  for(let c of roots){
   const wide=c.cs===cols&&cols>1;
   if(!c.value&&c.rs===1&&c.cs===1&&rt[c.r]>=3&&ct[c.c]>=3&&rt[c.r]===nr[c.r]-1&&ct[c.c]>=.78*nc[c.c])c.mark=true;
   cells[c.r][c.c]={v:c.value,cs:c.cs,rs:c.rs,check:!!c.mark,reason:c.reason||'',align:wide?1:c.align,weight:c.weight,ink:c.inkHeight,
    contentBox:actualBox(c),flowRows:!ruled&&c.pieces.length>1?physicalLines(c):null,bg:c.background||'FFFFFF',fg:c.foreground||'17212B',box:[c.left,c.top,c.w,c.h]};
  }
  const notes=kind==='document'&&m?await margins(G,job,m,model,tick):{};
  await tick('正在整理识别结果',100);
  return {book:{cells,rows,cols,X,Y,W,H,format,ruled,...notes},warped,offsetX,offsetY};
 }
 return {accel,buildRuntime,run,ctc,decode,extract,readText,detect};
}
function ImageHost(){
 const common=Shared(),seg=Segments(common),engine=Recognition(common,seg);
 let model=null;
 function load(files){model=engine.buildRuntime(ort,files)}
 async function run(job,files,notify,cancel){
  if(!model)load(files);
  return engine.run(job,model,async(s,percent)=>{
   if(cancel())throw Error('CANCELED');
   notify(s,percent);
   await new Promise(resolve=>setTimeout(resolve,0));
   if(cancel())throw Error('CANCELED');
  });
 }
 return {run,release(){if(model)model.release();model=null}};
}