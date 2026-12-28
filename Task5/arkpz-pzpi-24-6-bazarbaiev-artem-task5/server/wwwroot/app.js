'use strict';
const $=id=>document.getElementById(id);
const number=id=>Number($(id).value);
const text=(id,value)=>$(id).textContent=value;
const fmt=(x,n=2)=>x==null?'—':x.toFixed(n).replace('.',',');
const date=v=>v?v.slice(0,10).split('-').reverse().join('.'):'—';
const showError=msg=>{$('error').hidden=!msg;text('error',msg)};
let profile,adminKey='',packet=null,account,device;
async function api(path,method='GET',body,key=profile?.key){
  const headers={'Content-Type':'application/json'};
  if(key)headers[path.startsWith('/admin/')?'X-Admin':'X-Key']=key;
  const r=await fetch('/api'+path,{method,headers,body:JSON.stringify(body)});
  if(!r.ok)throw Error('HTTP '+r.status+' · '+({401:'Перевір ключ або стан профілю.',404:'Перевір доступ до ваг.',400:'Перевір вхідні параметри.',409:'Вимірювання конфліктує з наявним записом.'}[r.status]||'Перевір сервер.'));
  return {status:r.status,data:r.status===204?null:await r.json()};
}
function on(id,fn,type='click'){
  $(id).addEventListener(type,async e=>{
    e.preventDefault();showError('');
    try{await fn()}catch(err){showError(err.message)}
  });
}
function entry(parent,...values){
  const row=document.createElement('div');row.className='entry';
  values.forEach((s,i)=>{const a=document.createElement(i?'span':'strong');a.textContent=s;row.append(a)});
  $(parent).append(row);
}
function chart(points,goal){
  if(!points.length){text('chart','Немає даних');return}
  const ys=[...points.map(p=>p.mass),goal];
  const low=Math.min(...ys)-.25,high=Math.max(...ys)+.25;
  const Y=m=>18+184*(high-m)/(high-low);
  const coords=points.map(p=>[60+570*(Date.parse(p.date)-Date.parse(points[0].date))/Math.max(1,Date.parse(points.at(-1).date)-Date.parse(points[0].date)),Y(p.mass)]);
  const path=coords.map(p=>p.join(',')).join(' ');
  let svg='<svg viewBox="0 0 655 240" role="img" aria-label="Графік медіан маси"><defs><linearGradient id="fill" x2="0" y2="1"><stop stop-color="#73ccac" stop-opacity=".38"/><stop offset="1" stop-color="#73ccac" stop-opacity=".02"/></linearGradient></defs>';
  for(let i=0;i<5;i++){
    const v=low+(high-low)*i/4;
    svg+='<path stroke="#e0e9e3" d="M56 '+Y(v)+'H640"/><text x="4" y="'+(Y(v)+4)+'" fill="#557069" font-size="12">'+fmt(v,2)+'</text>';
  }
  svg+='<polygon points="60,202 '+path+' 630,202" fill="url(#fill)"/><path d="M56 '+Y(goal)+'H640" stroke="#b17a22" stroke-width="2" stroke-dasharray="6 6"/><polyline points="'+path+'" stroke="#138269" fill="none" stroke-width="3"/>';
  coords.forEach(([x,y],i)=>{
    svg+='<circle cx="'+x+'" cy="'+y+'" r="5" stroke="#138269" stroke-width="3" fill="white"><title>'+fmt(points[i].mass)+' кг</title></circle>';
    if(i%Math.ceil(points.length/8)===0)svg+='<text x="'+x+'" y="227" font-size="12" fill="#536d65" text-anchor="middle">'+date(points[i].date).slice(0,5)+'</text>';
  });
  $('chart').innerHTML=svg+'</svg>';
}
async function overview(){
  const target=number('target');
  const {data:s}=await api('/analysis?heightM='+number('height')+'&targetKg='+target);
  text('last',fmt(s.days.at(-1)?.mass)+' кг');text('mean',fmt(s.mean)+' кг');
  text('num','Днів із даними: '+s.days.length);text('bmi',fmt(s.bmi));text('slope',fmt(s.changePerDay)+' кг');
  text('date',s.forecast?date(s.forecast):'Без прогнозу');text('reason',s.message);chart(s.days,target);
  const {data:rows}=await api('/readings?take=100');
  text('total','Записів у вибірці: '+rows.length);text('history','');
  rows.forEach(r=>entry('history',fmt(r.kg,3)+' кг',date(r.takenUtc)+' · '+r.takenUtc.slice(11,19)+' UTC',r.id.slice(0,8)));
}
const admin=(path,method,body)=>api('/admin/'+path,method,body,adminKey);
async function management(){
  $('access').hidden=!!adminKey;$('panel').hidden=!adminKey;
  if(!adminKey)return;
  const {data:p}=await admin('settings');
  $('days').value=p.minDays;$('horizon').value=p.horizon;
  account=(await admin('accounts')).data.find(x=>x.id===profile.userId);
  device=(await admin('scales')).data.find(x=>x.id===profile.scaleId);
  text('user',account.blocked?'Розблокувати профіль':'Заблокувати профіль');
  text('scale',device.disabled?'Увімкнути ваги':'Вимкнути ваги');
  const events=(await admin('events')).data;
  text('events',events.length?'':'Журнал порожній');
  events.forEach(e=>entry('events',e.action,e.target?.slice(0,8)||'Правила',date(e.atUtc)+' · '+e.atUtc.slice(11,19)));
}
async function tab(id){
  showError('');
  document.querySelectorAll('section').forEach(el=>el.hidden=el.id!==id);
  document.querySelectorAll('nav button').forEach(el=>el.classList.toggle('active',el.dataset.tab===id));
  text('heading',{home:'Динаміка маси тіла',sensor:'Налаштування ваг',admin:'Керування системою'}[id]);
  if(id==='home'){
    try{await overview()}catch(e){$('home').hidden=true;throw e}
  }
  if(id==='admin')await management();
}
document.querySelectorAll('nav button').forEach(b=>b.onclick=()=>tab(b.dataset.tab).catch(e=>showError(e.message)));
on('goal',overview,'submit');
function reset(){
  text('da',fmt(number('a'))+' кг');text('db',fmt(number('b'))+' кг');
  text('receipt','');text('count','');text('stable','ОЧІКУВАННЯ');text('value','—');text('payload','Немає запису для передавання');
  packet=null;$('send').disabled=$('repeat').disabled=true;
}
$('measure').addEventListener('input',reset);reset();
on('measure',async()=>{
  reset();
  const {data:s}=await api('/scales/'+profile.scaleId+'/sessions','POST');
  const lb=$('units').value==='lb';
  const {data:r}=await api('/lab/sample','POST',{a:number('a'),b:number('b'),delta:number('delta'),limit:number('limit'),lb,session:s.id},profile.device);
  text('stable',{motion:'НЕСТАБІЛЬНО',range:'ПЕРЕВАНТАЖЕННЯ',empty:'ПОРОЖНЬО',ready:'СТАБІЛЬНО'}[r.state]);
  if(r.state!=='ready'){text('payload','Вимірювання відхилено. Перевір навантаження й межу стабільності.');return}
  text('value',fmt(r.display)+(lb?' lb':' кг'));packet=r.body;
  text('payload',JSON.stringify(packet,null,2));$('send').disabled=false;
},'submit');
async function upload(){
  if(!packet)return;
  const response=await api('/readings','POST',packet,profile.device);
  entry('receipt','HTTP '+response.status,response.status===201?'Створено':'Повтор без дублювання');
  $('send').disabled=true;$('repeat').disabled=false;
  const rows=(await api('/readings?take=100')).data;
  text('count','Записів із цим ID: '+rows.filter(r=>r.id===packet.id).length);
}
on('send',upload);on('repeat',upload);
on('login',async()=>{
  adminKey=$('password').value;$('password').value='';
  try{await admin('settings')}catch(e){adminKey='';throw e}
  await management();
},'submit');
on('logout',async()=>{adminKey='';await management()});
on('settings',async()=>{
  await admin('settings','PUT',{minDays:number('days'),horizon:number('horizon')});
  text('applied','Зміни збережено. Відкрий огляд, щоб перевірити прогноз.');await management();
},'submit');
on('user',async()=>{await admin('accounts/'+account.id+'?blocked='+!account.blocked,'PUT');await management()});
on('scale',async()=>{await admin('scales/'+device.id+'?disabled='+!device.disabled,'PUT');await management()});
(async()=>{
  await api('/health');
  profile=JSON.parse(sessionStorage.getItem('lab-profile')||'null');
  if(!profile){
    profile=(await api('/lab/profile','POST')).data;
    sessionStorage.setItem('lab-profile',JSON.stringify(profile));
  }
  await overview();text('status','API підключено');
})().catch(e=>{text('status','Перевір доступ');showError(e.message)});
