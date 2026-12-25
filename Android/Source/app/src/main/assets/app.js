'use strict';
const main = document.getElementById('main'), nav = document.getElementById('nav'), modal = document.getElementById('modal'), notice = document.getElementById('notice');
const menu = document.getElementById('menu'), drawer = document.getElementById('drawer');
const closeDrawer = document.getElementById('closeDrawer');
function setDrawer(open, restoreFocus = true) {
    document.body.classList.toggle('drawer-open', open);
    drawer.setAttribute('aria-hidden', String(!open));
    menu.setAttribute('aria-expanded', String(open));
    document.querySelector('header').inert = open;
    main.inert = open;
    if (open) (nav.querySelector('[aria-current="page"]') || closeDrawer).focus();
    else if (restoreFocus && !menu.hidden) menu.focus();
}
menu.onclick = () => setDrawer(true);
closeDrawer.onclick = document.getElementById('drawerBackdrop').onclick = () => setDrawer(false);
window.handleAndroidBack = () => {
    if (!document.body.classList.contains('drawer-open')) return false;
    setDrawer(false);
    return true;
};
document.addEventListener('keydown', event => {
    if (event.key === 'Escape' && window.handleAndroidBack()) event.preventDefault();
});
let address = '', user = null, page = 'home', version = 0, serial = 0;
const pending = new Map();
window.finishRequest = (id, status, raw) => {
    const callback = pending.get(id);
    pending.delete(id);
    if (callback) callback(status, raw);
};
function api(path, method = 'GET', data, server = address) {
    return new Promise((resolve, reject) => {
        const id = ++serial;
        pending.set(id, (status, raw) => {
            let body;
            try { body = raw ? JSON.parse(raw) : null; } catch { body = raw; }
            if (status >= 200 && status < 300) resolve(body);
            else {
                const loginError = path === 'auth/demo-login'
                    ? ({404: '账号不存在', 401: '密码错误'})[status] : null;
                reject(new Error(loginError || body?.title || body?.message ||
                    (status ? '请求失败，请稍后重试。' : '无法连接服务端，请检查网络后重试。')));
            }
        });
        DormLinkNative.request(id, server, '/api/' + path, method, user?.userId || '', data === undefined ? '' : JSON.stringify(data));
    });
}
const student = {home:'学生首页',dorm:'本宿舍信息',affairs:'公共事务',expenses:'共同账本',moments:'宿舍时刻',rotations:'轮值日程',notifications:'消息通知',hygiene:'卫生整改',resources:'共享资源',repairs:'故障报修',announcements:'查看公告',feedback:'意见反馈',settings:'系统设置'};
const manager = {home:'宿管首页',notifications:'消息通知',dorms:'宿舍信息管理',students:'总学生名单',announcements:'发布公告',repairs:'处理报修',violations:'违规记录',feedback:'学生反馈',hygiene:'卫生整改'};
const admin = () => user?.role === 'DormManager';
const route = key => (admin() ? 'admin/' : 'student/') + key;
const list = value => Array.isArray(value) ? value : [];
const now = () => new Date().toISOString();
const today = () => new Date(Date.now() - new Date().getTimezoneOffset()*60000).toISOString().slice(0,10);
function el(tag, value, cls) { const node = document.createElement(tag); if (value !== undefined) node.textContent = value; if (cls) node.className = cls; return node; }
function btn(label, run, cls) {
    const node = el('button', label, cls); node.type = 'button';
    node.onclick = async () => { node.disabled = true; notice.textContent = ''; try { await run(); } catch (e) { notice.textContent = e.message; } finally { node.disabled = false; } };
    return node;
}
function card(root, title, lines = []) {
    const node = el('section', undefined, 'card'); node.append(el('h2',title));
    for (const line of lines.filter(Boolean)) node.append(el('p',line));
    root.append(node); return node;
}
function bar(root) { const node = el('div', undefined, 'bar'); root.append(node); return node; }
function photo(root, src) {
    if (typeof src !== 'string' || !/^data:image\/(png|jpeg);base64,/i.test(src)) return;
    const thumb = btn('', () => {
        const viewer = el('dialog', undefined, 'photo-viewer');
        const image = el('img'); image.src = src; image.alt = '附件大图';
        viewer.append(image, btn('关闭大图', () => viewer.close()));
        viewer.addEventListener('close', () => viewer.remove(), {once:true});
        document.body.append(viewer);
        viewer.showModal();
    }, 'photo-thumb');
    thumb.setAttribute('aria-label', '查看附件大图');
    const image = el('img'); image.src = src; image.alt = '附件缩略图';
    thumb.append(image); root.append(thumb);
}
function filteredCards(root, rows, renderCard, {search, filters = [], sort, empty = '空空如也'} = {}) {
    const panel = bar(root), results = el('div');
    const searchBox = search ? el('input') : null;
    const selectors = filters.map(([label, options, matches]) => {
        const select = el('select');
        select.setAttribute('aria-label',label);
        for (const [key, caption] of [['','全部 '+label], ...options]) {
            const option = el('option',caption); option.value = key; select.append(option);
        }
        panel.append(select);
        return [select, matches];
    });
    if (searchBox) {
        searchBox.type = 'search'; searchBox.placeholder = '搜索';
        searchBox.setAttribute('aria-label','搜索'); panel.prepend(searchBox);
    }
    const sortBox = sort ? el('select') : null;
    if (sortBox) {
        sortBox.setAttribute('aria-label','排序');
        for (const [caption] of sort) sortBox.append(el('option',caption));
        panel.append(sortBox);
    }
    root.append(results);
    function render() {
        const query = searchBox?.value.trim().toLocaleLowerCase();
        const visible = rows.filter(row =>
            (!query || search(row).some(value => String(value ?? '').toLocaleLowerCase().includes(query))) &&
            selectors.every(([select, matches]) => !select.value || matches(row, select.value)));
        if (sortBox) visible.sort(sort[sortBox.selectedIndex][1]);
        results.replaceChildren();
        for (const row of visible) {
            renderCard(results, row);
            if(row.id)results.lastElementChild.dataset.recordId=row.id;
        }
        if (!visible.length) results.append(el('p',empty,'muted'));
    }
    panel.oninput = render;
    render();
}
const statusFilter = options => ['状态',options,(row,key)=>row.status===key];
function field(label,key,kind='text',value='',choices=[],required=true) { return {label,key,kind,value,choices,required}; }
function choices(rows, name='name') { return rows.map(row => [row.id,row[name]]); }
function images(files) {
    return Promise.all(Array.from(files, file => new Promise((resolve,reject) => {
        const reader = new FileReader();
        reader.onload = () => resolve(reader.result);
        reader.onerror = () => reject(new Error('无法读取图片'));
        reader.readAsDataURL(file);
    })));
}
function form(title, fields, submit, preview) {
    modal.replaceChildren(el('h2',title));
    const f = el('form'), values = {};
    modal.append(f);
    for (const spec of fields) {
        const label = el('label',spec.label); f.append(label);
        if (spec.kind === 'many') {
            const box = el('div'), order = [...(spec.value || [])];
            for (const [key, name] of spec.choices) {
                const item = el('label'), input = el('input'); input.type='checkbox'; input.value=key;
                input.checked = order.includes(key);
                input.addEventListener('input', () => {
                    if(input.checked) order.push(key);
                    else order.splice(order.indexOf(key),1);
                });
                item.append(input,document.createTextNode(' '+name)); box.append(item);
            }
            label.append(box); values[spec.key] = () => [...order];
            continue;
        }
        const input = el(spec.kind === 'select' ? 'select' : spec.kind === 'textarea' ? 'textarea' : 'input');
        if (spec.kind === 'select') for (const [key,name] of spec.choices) { const option=el('option',name); option.value=key; input.append(option); }
        else if (spec.kind === 'images' || spec.kind === 'xlsx') {
            input.type='file';
            input.accept=spec.kind==='xlsx'?'.xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet':'image/png,image/jpeg';
            input.multiple=spec.kind==='images';
        }
        else if (input.tagName === 'INPUT') { input.type=spec.kind; if (spec.kind==='number') input.step='any'; }
        if (!['images','xlsx'].includes(spec.kind) && (spec.kind !== 'select' || spec.value)) input.value=spec.value;
        input.required=spec.required; label.append(input);
        values[spec.key] = () => ['images','xlsx'].includes(spec.kind) ? images(input.files) : spec.kind === 'number' ? input.valueAsNumber : input.value.trim();
    }
    if (preview) {
        const hint = el('p','','muted'); f.append(hint);
        const update = () => { hint.textContent = preview(Object.fromEntries(Object.entries(values).map(([key,read])=>[key,read()]))); };
        f.addEventListener('input',update); update();
    }
    const error = el('p', '', 'error'), controls=bar(f), send=el('button','确认','primary');
    controls.append(btn('取消',()=>modal.close()),send); send.type='submit'; f.append(error);
    f.onsubmit=async event=>{event.preventDefault();send.disabled=true;try {
        const result={}; for(const [key,read] of Object.entries(values)) result[key]=await read();
        await submit(result);modal.close();await show(page);
    } catch(e){error.textContent=e.message;}finally{send.disabled=false;}};
    if (!modal.open) modal.showModal();
}
function detail(title, render) {
    modal.replaceChildren(el('h2',title));
    render(modal);
    modal.append(btn('关闭',()=>modal.close()));
    if (!modal.open) modal.showModal();
}
function mutate(path,method='POST',body) { return async () => { await api(path,method,body); await show(page); }; }
function remove(path) { return () => form('确认删除',[],()=>api(path,'DELETE')); }
const description = (label='说明',key='description',value='')=>field(label,key,'textarea',value);
const picture = (key='images',required=false)=>field(required?'整改后图片（必选）':'图片（可选）',key,'images','',[],required);
const statuses = {Unhandled:'未处理',InProgress:'处理中',Pending:'待处理',Completed:'已完成',Cancelled:'已取消',Replied:'已回复',Active:'待结清',Settled:'已结清',Resolved:'已处理',Low:'低',Normal:'普通',High:'高'};
const displayStatus = value => statuses[value] || value || '';
async function connectServer() {
    const manual = localStorage.getItem('serverOverride');
    const candidates = manual ? [manual] : await new Promise(resolve => {
        const id = ++serial;
        pending.set(id, (_, raw) => resolve(JSON.parse(raw)));
        DormLinkNative.discover(id);
    });
    const results = await Promise.all(candidates.map(async candidate => {
        try { const health = await api('health','GET',undefined,candidate); return health?.status === 'Healthy' ? candidate : null; }
        catch { return null; }
    }));
    const available = results.filter(Boolean);
    if (!available.length) throw Error(manual ? '无法连接指定的宿联服务，请检查连接设置。' :
        '没有找到宿联服务。请启动电脑上的局域网服务，并确认手机和电脑在同一 Wi-Fi。');
    if (available.length > 1) throw Error('发现多台宿联服务，请在连接设置中选择要连接的电脑地址。');
    return available[0];
}
const sessionKey = 'dormlinkSession';
function loadSavedSession() {
    try {
        const saved = JSON.parse(localStorage.getItem(sessionKey));
        if (!saved || !['Student','DormManager'].includes(saved.user?.role) ||
            !/^[0-9a-f-]{36}$/i.test(saved.user?.userId||'')) return null;
        const origin = new URL(saved.address);
        if (!['http:','https:'].includes(origin.protocol) || origin.origin !== saved.address) return null;
        return saved;
    } catch { return null; }
}
async function openHome() {
    menu.hidden=false;
    document.getElementById('logout').hidden=false;
    document.getElementById('drawerRole').textContent=admin()?'宿管端':'学生端';
    await show('home');
}
function login() {
    setDrawer(false, false); menu.hidden=true; document.getElementById('logout').hidden=true; main.replaceChildren(el('h1','账号登录'));
    const f=el('form'), account=el('input'), password=el('input');
    account.autocomplete='username'; password.type='password'; password.autocomplete='current-password';
    for (const [caption,input] of [['账号',account],['密码',password]]) { const label=el('label',caption);input.required=true;label.append(input);f.append(label); }
    const submit=el('button','登录','primary'), error=el('p','','error'); f.append(submit,error);main.append(f);
    main.append(btn('连接设置',()=>form('连接设置',[field('手动服务器地址（留空则自动连接）','server','url',localStorage.getItem('serverOverride')||'',[],false)],x=>{
        if(!x.server){localStorage.removeItem('serverOverride');return;}
        const url=new URL(x.server);
        if(!['http:','https:'].includes(url.protocol)||url.username||url.password)throw Error('请输入有效的服务器 HTTP 地址');
        localStorage.setItem('serverOverride',url.origin);
    })));
    f.onsubmit=async event=>{event.preventDefault();submit.disabled=true;error.textContent='';try{
        submit.textContent='正在连接…';
        address=await connectServer();user=await api('auth/demo-login','POST',{account:account.value.trim(),password:password.value});
        const {userId,name,role,account: username}=user;
        localStorage.setItem(sessionKey,JSON.stringify({address,user:{userId,name,role,account:username}}));
        password.value='';
        await openHome();
    }catch(e){error.textContent=e.message;}finally{submit.disabled=false;submit.textContent='登录';}};
}
document.getElementById('logout').onclick=()=>{
    localStorage.removeItem(sessionKey);
    user=null;address='';version++;badgeCounts.clear();renderBadges();notice.textContent='';login();
};
const names = () => admin() ? manager : student;
const badgeCounts = new Map();
let badgeVersion = 0;
function renderBadges() {
    const top = document.getElementById('menuUnread');
    const total = badgeCounts.get('notifications') || 0;
    top.textContent = String(total);
    top.hidden = total === 0;
    menu.setAttribute('aria-label', total ? '打开导航菜单，'+total+' 条未读消息' : '打开导航菜单');
    for (const [key,n] of badgeCounts) {
        const node=nav.querySelector('[data-page="'+key+'"]');
        if(!node)continue;
        const badge=node.querySelector('.nav-badge');
        badge.textContent=String(n);
        badge.hidden=!(n>0);
        node.setAttribute('aria-label',names()[key]+(n>0?'，'+n+' 条':''));
    }
}
function pendingRotation(plan, date, userId) {
    return plan?.isEnabled && list(plan.tasks).some(task=>task.date===date && task.memberId===userId && !task.isCompleted) ? 1 : 0;
}
function unreadItems(rows, notices, type, eligible = () => true) {
    const related = new Set(list(notices).filter(n=>!n.isRead && n.relatedType===type).map(n=>n.relatedId));
    return list(rows).filter(x=>eligible(x) && related.has(x.id)).length;
}
async function unreadIds(type) {
    try {
        const rows=await api(route('notifications'));
        return new Set(list(rows).filter(n=>!n.isRead && n.relatedType===type).map(n=>n.relatedId));
    } catch { return new Set(); }
}
function markCard(node, label='') {
    node.classList.toggle('unread-notice',label==='未读');
    node.classList.toggle('pending-card',label==='待完成');
    const heading=node.querySelector('h2');
    heading.querySelector('.card-state')?.remove();
    if(label)heading.append(el('span',label,'card-state'));
}
async function badges() {
    const active=user;if(!active)return;
    const current=++badgeVersion;
    const save=(key,n)=>{if(user===active&&current===badgeVersion){badgeCounts.set(key,n);renderBadges();}};
    const notices=api(route('notifications'));
    if(admin()){
        try {
            const unread=list(await notices).filter(x=>!x.isRead);
            save('notifications',unread.length);
            for(const [key,type] of [['repairs','repair'],['feedback','feedback'],['hygiene','hygiene']])
                save(key,new Set(unread.filter(n=>n.relatedType===type).map(n=>n.relatedId)).size);
        } catch { /* Keep the previous counts when the server cannot be reached. */ }
        return;
    }
    const updates=[
        notices.then(rows=>save('notifications',list(rows).filter(x=>!x.isRead).length)),
        api('student/hygiene/pending-count').then(n=>save('hygiene',n)),
        api('student/announcements').then(rows=>save('announcements',list(rows).filter(x=>!x.isRead).length)),
        api('student/rotations').then(plan=>save('rotations',pendingRotation(plan,today(),active.userId)))
    ];
    for(const [key,type,eligible] of [
        ['affairs','affair'],['expenses','expense'],
        ['repairs','repair',x=>x.studentId===active.userId && x.status==='Completed'],
        ['feedback','feedback',x=>x.studentId===active.userId && x.status==='Replied']
    ]) updates.push(Promise.all([api('student/'+key),notices]).then(([rows,ns])=>save(key,unreadItems(rows,ns,type,eligible))));
    await Promise.allSettled(updates);
}
setInterval(()=>{if(document.visibilityState==='visible')void badges();},15000);
document.addEventListener('visibilitychange',()=>{if(document.visibilityState==='visible')void badges();});
async function show(key, recordId) {
    if(!user)return;
    page=key; const token=++version;
    nav.replaceChildren();
    for (const [id,label] of Object.entries(names())) {
        const node=btn(label,()=>{setDrawer(false);return show(id);},id===key?'selected':'');
        node.dataset.page=id;
        if(id===key)node.setAttribute('aria-current','page');
        const badge=el('span','','nav-badge');badge.hidden=true;badge.setAttribute('aria-hidden','true');
        node.append(badge);nav.append(node);
    }
    renderBadges();
    const body=el('div'), actions=el('div',undefined,'bar');
    actions.append(btn('刷新',()=>show(key)));
    main.replaceChildren(el('h1',names()[key]),actions,body);body.append(el('p','加载中…','muted'));
    try {
        const handler=pages[key]; const staging=el('div'), toolbar=el('div',undefined,'bar');
        await handler(staging,toolbar);
        if(token!==version)return;
        if(!staging.childElementCount)staging.append(el('p','空空如也','muted'));
        body.replaceChildren(...staging.childNodes);actions.append(...toolbar.childNodes);
        if(recordId){
            const item=Array.from(body.querySelectorAll('[data-record-id]')).find(node=>node.dataset.recordId===recordId);
            if(item){item.classList.add('linked-card');item.scrollIntoView({block:'center'});}
        }
    }catch(e){if(token===version)body.replaceChildren(el('p',e.message,'error'));}
    if(token===version)void badges();
}
async function dorms() { return list(await api('admin/dorms')); }
async function members() { return list((await api('student/dorm')).members); }
function dateText(value) {
    if (!value) return '';
    if (/^\d{4}-\d{2}-\d{2}$/.test(value)) return value;
    const date = new Date(value);
    if (Number.isNaN(date.getTime())) return '';
    const local = new Date(date.getTime() - date.getTimezoneOffset()*60000);
    return local.toISOString().slice(0,16).replace('T',' ');
}
const money = amount => '¥'+Number(amount ?? 0).toFixed(2);
function requirePhotos(value) { if(!value.length || value.length>5)throw Error('请选择 1 至 5 张图片'); }
const pages={};
window.addEventListener('DOMContentLoaded',()=>{
    const saved=loadSavedSession();
    if(!saved){login();return;}
    user=saved.user;
    address=saved.address;
    void openHome();
});
