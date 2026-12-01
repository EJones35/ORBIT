const $=s=>document.querySelector(s);
const RELAY_URL="https://orbit-relay.scratchdb.workers.dev";
const savedUrl=localStorage.getItem("orbit.url");
const state={url:savedUrl===RELAY_URL?savedUrl:RELAY_URL,token:localStorage.getItem("orbit.token")||"",system:null};
const pages=["home","actions","system","media","empty-epsilon","settings"];
const DEFAULT_ACTIONS=[
{id:"ee-launch",name:"Launch EmptyEpsilon",type:"app",target:"C:\\Users\\ethan\\Downloads\\Win32_EmptyEpsilon_EE-2024.12.08\\EmptyEpsilon\\EmptyEpsilon.exe",description:"Start the EmptyEpsilon simulator"},
{id:"ee-folder",name:"Open EmptyEpsilon folder",type:"folder",target:"C:\\Users\\ethan\\Downloads\\Win32_EmptyEpsilon_EE-2024.12.08\\EmptyEpsilon",description:"Browse the simulator installation"},
{id:"ee-scripts",name:"Open EE scripts",type:"folder",target:"C:\\Users\\ethan\\Downloads\\Win32_EmptyEpsilon_EE-2024.12.08\\EmptyEpsilon\\scripts",description:"Edit mission and Lua scripts"},
{id:"orbit-folder",name:"Open ORBIT project",type:"folder",target:"C:\\Users\\ethan\\Coding\\ORBIT",description:"Open the ORBIT source and configuration"},
{id:"python-folder",name:"Open Python projects",type:"folder",target:"C:\\Users\\ethan\\Coding\\Python",description:"Open your Python workspace"}
];
let actions=loadActions();
let editingId=null;
function loadActions(){try{const v=JSON.parse(localStorage.getItem("orbit.actions"));return Array.isArray(v)?v:DEFAULT_ACTIONS.map(x=>({...x}));}catch{return DEFAULT_ACTIONS.map(x=>({...x}));}}
function saveActions(){localStorage.setItem("orbit.actions",JSON.stringify(actions));renderActions();}
function escapeHtml(s){return String(s).replace(/[&<>"']/g,c=>({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;","'":"&#39;"}[c]));}
function navigate(page){if(!pages.includes(page))return;document.querySelectorAll(".page").forEach(e=>e.classList.toggle("active",e.id==="page-"+page));document.querySelectorAll(".nav-item").forEach(e=>e.classList.toggle("active",e.dataset.page===page));history.replaceState(null,"","#"+page);if(page==="system")refreshSystem();if(page==="actions")renderActions();}
function toast(t){const e=$("#toast");e.textContent=t;e.classList.add("show");setTimeout(()=>e.classList.remove("show"),2400);}
function tick(){const d=new Date(),h24=localStorage.getItem("orbit.clock24")!=="false";const fmt={hour:"2-digit",minute:"2-digit",hour12:!h24};$("#clock").textContent=d.toLocaleTimeString([],fmt);$("#time-metric").textContent=d.toLocaleTimeString([],fmt);$("#time-detail").textContent=d.toLocaleDateString([],{weekday:"long",month:"long",day:"numeric"});$("#date-label").textContent=d.toLocaleDateString([],{weekday:"short",day:"numeric",month:"short"});}
function setConnection(ok){$("#connection-label").textContent=ok?"PC CONNECTED":"LOCAL MODE";$("#pc-status").textContent=ok?"ONLINE":"NOT CONNECTED";$("#pc-status").className="pill "+(ok?"online":"offline");$("#settings-status").textContent=ok?"CONNECTED":"NOT PAIRED";$("#settings-status").className="pill "+(ok?"online":"");$("#pc-name").textContent=ok?(state.system?.hostName||"Windows PC"):"—";$("#pc-detail").textContent=ok?"Connected to Windows companion.":"Pair a Windows PC in Settings.";}
async function api(path){if(!state.url||!state.token)throw Error("Enter your Windows pairing token in Settings first.");const r=await fetch(state.url.replace(/\/$/,"")+path,{headers:{Authorization:"Bearer "+state.token}});if(!r.ok)throw Error("ORBIT relay returned "+r.status);return r.json();}
async function test(){try{state.system=await api("/api/status");setConnection(true);$("#message").textContent="Connection verified.";return true;}catch(e){setConnection(false);$("#message").textContent=e.message;return false;}}
async function refreshSystem(){try{const s=await api("/api/system");state.system=s;$("#sys-host").textContent=s.hostName;$("#sys-os").textContent=s.os;$("#sys-cpu").textContent=s.processorCount;$("#sys-memory").textContent=s.memoryTotalGb+" GB";$("#service-status").textContent="RUNNING";$("#service-status").className="pill online";$("#service-detail").textContent="Companion online · "+s.machineName;setConnection(true);}catch(e){$("#service-status").textContent="OFFLINE";$("#service-status").className="pill offline";$("#service-detail").textContent=e.message;setConnection(false);}}
function renderActions(){
 const host=$("#action-list");if(!host)return;
 host.innerHTML=actions.length?actions.map((a,i)=>'<article class="action-card"><div class="action-icon">'+(a.type==="app"?"▶":a.type==="file"?"▤":"▰")+'</div><div class="action-info"><h3>'+escapeHtml(a.name)+'</h3><p>'+escapeHtml(a.description||a.target)+'</p><small>'+escapeHtml(a.type.toUpperCase())+' · '+escapeHtml(a.target)+'</small></div><div class="action-buttons"><button class="primary action-run" data-run="'+escapeHtml(a.id)+'">Run</button><button class="quiet" data-copy="'+escapeHtml(a.id)+'">Copy path</button><button class="quiet" data-edit="'+escapeHtml(a.id)+'">Edit</button><button class="quiet danger" data-delete="'+escapeHtml(a.id)+'" aria-label="Delete '+escapeHtml(a.name)+'">×</button></div></article>').join(""):'<div class="panel empty"><h2>No actions yet</h2><p>Add your first shortcut using the button above.</p></div>';
}
async function executeAction(action,button){
 if(!["app","folder","file"].includes(action.type)){toast("Unsupported action type.");return;}
 if(!confirm("Run ?"+action.name+"? on your Windows PC?"))return;
 button.disabled=true;button.textContent="Starting?";
 try{const r=await fetch(state.url.replace(/\/$/,"")+"/api/actions/execute",{method:"POST",headers:{"Authorization":"Bearer "+state.token,"Content-Type":"application/json"},body:JSON.stringify({type:action.type,target:action.target})});const data=await r.json().catch(()=>({}));
 if(!r.ok)throw Error(data.detail||data.error||"PC returned HTTP "+r.status);
 toast("Started on Windows PC.");button.textContent="Run ?";
 }catch(e){toast(e.message||"Could not run action.");button.textContent="Run ?";}
 finally{button.disabled=false;}
}
function openEditor(id=null){
 editingId=id;const a=id?actions.find(x=>x.id===id):null;
 $("#action-editor").hidden=false;$("#editor-title").textContent=a?"Edit action":"New action";
 $("#action-name").value=a?.name||"";$("#action-type").value=a?.type||"folder";$("#action-target").value=a?.target||"";$("#action-description").value=a?.description||"";
 $("#action-name").focus();
}
function closeEditor(){$("#action-editor").hidden=true;editingId=null;}
$("#action-list").addEventListener("click",async e=>{
 const run=e.target.closest("[data-run]");if(run){const a=actions.find(x=>x.id===run.dataset.run);if(a)executeAction(a,run);}
 const copy=e.target.closest("[data-copy]");if(copy){const a=actions.find(x=>x.id===copy.dataset.copy);if(a){try{await navigator.clipboard.writeText(a.target);toast("Target path copied.");}catch{toast("Clipboard unavailable.");}}}
 const edit=e.target.closest("[data-edit]");if(edit)openEditor(edit.dataset.edit);
 const del=e.target.closest("[data-delete]");if(del){const a=actions.find(x=>x.id===del.dataset.delete);if(a&&confirm("Delete “"+a.name+"”?")){actions=actions.filter(x=>x.id!==a.id);saveActions();toast("Action deleted.");}}
});
$("#add-action").addEventListener("click",()=>openEditor());
$("#cancel-action").addEventListener("click",closeEditor);
$("#action-form").addEventListener("submit",e=>{
 e.preventDefault();const item={id:editingId||("custom-"+Date.now()),name:$("#action-name").value.trim(),type:$("#action-type").value,target:$("#action-target").value.trim(),description:$("#action-description").value.trim()};
 if(!item.name||!item.target)return;
 if(editingId)actions=actions.map(x=>x.id===editingId?item:x);else actions.push(item);
 saveActions();closeEditor();toast("Action saved on this device.");
});
$("#reset-actions").addEventListener("click",()=>{if(confirm("Restore the original ORBIT default actions? This replaces your current action list.")){actions=DEFAULT_ACTIONS.map(x=>({...x}));saveActions();toast("Default actions restored.");}});
$("#navigation").addEventListener("click",e=>{const b=e.target.closest("[data-page]");if(b)navigate(b.dataset.page);});
document.addEventListener("click",e=>{const b=e.target.closest("[data-go]");if(b)navigate(b.dataset.go);});
$("#connection-form").addEventListener("submit",async e=>{e.preventDefault();state.url=$("#api-url").value.trim().replace(/\/$/,"")||RELAY_URL;state.token=$("#api-token").value.trim();localStorage.setItem("orbit.url",state.url);localStorage.setItem("orbit.token",state.token);await test();});
$("#disconnect").addEventListener("click",()=>{state.url=RELAY_URL;state.token="";state.system=null;localStorage.setItem("orbit.url",RELAY_URL);localStorage.removeItem("orbit.token");$("#api-url").value=RELAY_URL;$("#api-token").value="";$("#message").textContent="Pairing token removed.";setConnection(false);});
$("#refresh").addEventListener("click",refreshSystem);
$("#compact").addEventListener("change",e=>{document.body.classList.toggle("compact",e.target.checked);localStorage.setItem("orbit.compact",String(e.target.checked));});
$("#clock24").addEventListener("change",e=>{localStorage.setItem("orbit.clock24",String(e.target.checked));tick();});
$("#api-url").value=state.url;$("#api-token").value=state.token;$("#compact").checked=localStorage.getItem("orbit.compact")==="true";document.body.classList.toggle("compact",$("#compact").checked);$("#clock24").checked=localStorage.getItem("orbit.clock24")!=="false";
if("serviceWorker"in navigator)navigator.serviceWorker.register("./sw.js").catch(()=>{});tick();setInterval(tick,1000);if(state.token)test();renderActions();navigate(location.hash.slice(1)||"home");
