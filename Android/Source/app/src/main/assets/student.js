pages.home=async(root)=>{
    if(admin())return adminHome(root);
    const d=await api('student/dorm');
    const self=list(d.members).find(m=>m.id===user.userId);
    card(root,d.buildingName+' '+d.roomNumber,[user.name,self?.studentNumber,user.account,d.description]);
    const paths=['affairs','notifications','hygiene/pending-count','repairs','rotations','expenses/mine','announcements'];
    const data=await Promise.allSettled(paths.map(p=>api('student/'+p)));
    const value=i=>data[i].status==='fulfilled'?data[i].value:null;
    const active=list(value(0)).filter(x=>x.handlerId===user.userId&&x.status==='InProgress');
    const rotation=value(4)?.isEnabled?list(value(4).tasks).find(x=>x.memberId===user.userId&&x.date===today()):null;
    const stats=[
        ['affairs','我处理中的事务',active.length,0],
        ['notifications','未读消息',list(value(1)).filter(x=>!x.isRead).length,1],
        ['hygiene','待整改',value(2),2],
        ['repairs','处理中报修',list(value(3)).filter(x=>x.status==='InProgress').length,3],
        ['rotations','今日我的轮值',rotation?(rotation.isCompleted?'已完成':'待完成'):'无',4],
        ['expenses','我的账本','待偿还 '+money(value(5)?.toRepay)+' · 待收回 '+money(value(5)?.toReceive),5]
    ];
    for(const [key,label,count,index] of stats){
        const c=card(root,label,[data[index].status==='fulfilled'?String(count):'暂时无法读取']);
        c.append(btn('查看',()=>show(key)));
    }
    for(const x of [...active,...list(value(0)).filter(x=>!active.includes(x)).slice(0,3)])
        card(root,x.title,[x.description,displayStatus(x.status)]).append(btn('前往公共事务',()=>show('affairs',x.id)));
    for(const x of list(value(6)).slice(0,1)){
        const c=card(root,x.title,[x.body]);
        markCard(c,x.isRead?'':'未读');
        c.append(btn('查看公告',()=>show('announcements',x.id)));
    }
    for(const x of list(value(1)).slice(0,3)){
        const c=card(root,x.title,[x.content]);
        markCard(c,x.isRead?'':'未读');
        c.append(btn('查看消息',()=>show('notifications',x.id)));
    }
};
pages.dorm=async root=>{
    const d=await api('student/dorm');
    card(root,d.buildingName+' '+d.roomNumber,[d.description,'入住 '+list(d.members).length+' / '+d.capacity,'宿舍信息由宿管维护']);
    for(const m of list(d.members)){
        const c=card(root,m.name,[m.studentNumber,'入住 '+dateText(m.moveInAt),m.accommodationStatus,m.phoneNumber]);
        if(/^#[a-f\d]{6}$/i.test(m.avatarColor||''))c.style.borderInlineStart='4px solid '+m.avatarColor;
    }
};
async function readRelated(type,id){
    const path=route('notifications');
    const ns=list(await api(path));
    await Promise.all(ns.filter(n=>!n.isRead&&n.relatedType===type&&n.relatedId===id).map(n=>api(path+'/'+n.id+'/read','POST')));
}
pages.notifications=async(root,tools)=>{
    const path=route('notifications');
    tools.append(btn('全部已读',mutate(path+'/read-all')));
    const targets={announcement:'announcements',repair:'repairs',feedback:'feedback',rotation:'rotations',affair:'affairs',expense:'expenses',hygiene:'hygiene'};
    const labels={announcement:'宿管公告',repair:'报修进度',feedback:'反馈回复',rotation:'轮值提醒',affair:'公共事务',expense:'费用分摊',hygiene:'卫生整改'};
    const rows=list(await api(path)).sort((a,b)=>Date.parse(b.createdAt)-Date.parse(a.createdAt));
    const filter=el('select');filter.setAttribute('aria-label','通知类型');
    const categories=admin()?[['repair','新报修'],['feedback','学生反馈'],['hygiene','卫生整改']]:Object.entries(labels);
    for(const [key,label] of [['','全部'],...categories]){
        const option=el('option',label);option.value=key;filter.append(option);
    }
    const results=el('div');root.append(filter,results);
    function render(){
        results.replaceChildren();
        for(const n of rows.filter(x=>!filter.value||x.relatedType===filter.value)){
            const category=categories.find(([key])=>key===n.relatedType)?.[1]||'消息';
            const c=card(results,n.title,[category+' · '+(n.isRead?'已读':'未读'),n.content,dateText(n.createdAt)]);
            c.dataset.recordId=n.id;
            markCard(c,n.isRead?'':'未读');
            const actions=bar(c);
            async function read(){
                if(!n.isRead){
                    await api(path+'/'+n.id+'/read','POST');
                    n.isRead=true;render();void badges();
                }
            }
            actions.append(btn('查看详情',async()=>{
                await read();
                detail(n.title,r=>r.append(el('p',category),el('p',n.content),el('p',dateText(n.createdAt))));
            }));
            if(targets[n.relatedType])actions.append(btn('前往',async()=>{await read();await show(targets[n.relatedType],n.relatedId);}));
        }
        if(!results.childElementCount)results.append(el('p','暂无消息','muted'));
    }
    filter.onchange=render;render();
};
pages.settings=async root=>{
    const dorm=await api('student/dorm');
    const member=list(dorm.members).find(x=>x.id===user.userId);
    const c=card(root,user.name,['角色：学生','账号：'+user.account,'学号：'+(member?.studentNumber||user.account),dorm.buildingName+' '+dorm.roomNumber]);
    c.append(btn('修改密码',()=>form('修改密码',[field('原密码','currentPassword','password'),field('新密码','newPassword','password')],x=>api('auth/change-password','POST',x))));
};
pages.affairs=async(root,tools)=>{
    const unread=await unreadIds('affair');
    tools.append(btn('发布事务',()=>form('发布事务',[field('标题','title'),description()],x=>api('student/affairs','POST',x)),'primary'));
    const [rows,ms]=await Promise.all([api('student/affairs'),members()]);
    const name=id=>ms.find(m=>m.id===id)?.name||'—';
    filteredCards(root,list(rows),(target,a)=>{
        const p='student/affairs/'+a.id,c=card(target,a.title,[a.description,displayStatus(a.status),dateText(a.publishedAt)]);
        const ops=bar(c);
        markCard(c,unread.has(a.id)?'未读':'');
        ops.append(btn('详情',async()=>{await readRelated('affair',a.id);markCard(c);void badges();detail(a.title,r=>r.append(
            el('p',a.description),el('p',displayStatus(a.status)),el('p','发布人：'+name(a.publisherId)),
            el('p','发布时间：'+dateText(a.publishedAt)),el('p','处理人：'+name(a.handlerId)),
            el('p','完成时间：'+(dateText(a.completedAt)||'—')),el('p',a.hasExpense?'已登记公共费用':'无公共费用')));}));
        if(a.status==='Unhandled')ops.append(btn('开始处理',mutate(p+'/claim')));
        if(a.status==='InProgress'&&a.handlerId===user.userId)ops.append(btn('标记完成',()=>{
            detail('完成事务',r=>bar(r).append(btn('无公共费用',async()=>{await api(p+'/complete','POST',{hasExpense:false});modal.close();await show(page);}),btn('登记公共费用',()=>expenseForm(a,p))));
        }));
        if(a.status==='InProgress'&&a.handlerId===user.userId)ops.append(btn('取消认领',()=>form('确认取消认领',[],()=>api(p+'/unclaim','POST'))));
        if(a.publisherId===user.userId&&['Unhandled','InProgress'].includes(a.status))
            ops.append(btn('取消事务',()=>form('确认取消事务',[],()=>api(p+'/cancel','POST')),'danger'));
    },{search:a=>[a.title,a.description,name(a.publisherId)],filters:[statusFilter(['Unhandled','InProgress','Completed','Cancelled'].map(x=>[x,displayStatus(x)]))]});
};
async function expenseForm(affair, completion, existing) {
    const [membersList,affairs]=await Promise.all([members(),affair||existing?[]:api('student/affairs')]);
    const ms=choices(membersList);
    const fields=[field('名称','name','text',existing?.name||affair?.title||''),field('金额','amount','number',existing?.amount??''),
        field('付款人','payerId','select',existing?.payerId||user.userId,ms),
        field('分摊成员','participantIds','many',list(existing?.shares).map(s=>s.memberId),ms)];
    if(!affair&&!existing)fields.push(field('关联事务','affairId','select','',[['','无'],...choices(list(affairs),'title')],false));
    form(existing?'修改公共费用':'登记公共费用',fields,async x=>{
        if(!x.participantIds.length||!expenseCents(x.amount))throw Error('请输入最多两位小数的正金额并选择分摊成员');
        const expense={...x,category:existing?.category||'公共支出',spentAt:existing?.spentAt||now(),note:existing?.note,affairId:affair?.id||x.affairId||null};
        const path=existing?'student/expenses/'+existing.id:completion||'student/expenses';
        await api(path,existing?'PUT':'POST',completion?{hasExpense:true,expense}:expense);
    }, x=>{
        const cents=expenseCents(x.amount), count=x.participantIds.length;
        if(!cents||!count)return '填写金额并勾选成员后显示分摊预览。';
        const base=Math.floor(cents/count);
        return '分摊预览：'+x.participantIds.map((id,i)=>membersList.find(m=>m.id===id).name+' '+money((base+(i<cents%count?1:0))/100)).join('；');
    });
}
function expenseCents(amount) {
    const value=String(amount);
    if(!/^\d+(\.\d{1,2})?$/.test(value))return 0;
    const [whole,fraction='']=value.split('.');
    const cents=Number(whole)*100+Number(fraction.padEnd(2,'0'));
    return Number.isSafeInteger(cents)?cents:0;
}
pages.expenses=async(root,tools)=>{
    const unread=await unreadIds('expense');
    tools.append(btn('新增账目',()=>expenseForm(),'primary'));
    const [mine,rows,ms,affairs]=await Promise.all([api('student/expenses/mine'),api('student/expenses'),members(),api('student/affairs')]);
    const name=id=>ms.find(x=>x.id===id)?.name||'成员';
    card(root,'我的账本',['应承担 '+money(mine.share)+' · 已垫付 '+money(mine.advanced),'待偿还 '+money(mine.toRepay)+' · 待收回 '+money(mine.toReceive)]);
    const months=[...new Set(list(rows).map(x=>dateText(x.spentAt).slice(0,7)))].filter(Boolean).sort().reverse();
    filteredCards(root,list(rows),(target,x)=>{
        const p='student/expenses/'+x.id,c=card(target,x.name,[money(x.amount)+' · '+name(x.payerId)+'垫付',dateText(x.spentAt)]);
        const ops=bar(c);
        markCard(c,unread.has(x.id)?'未读':'');
        ops.append(btn('详情',async()=>{await readRelated('expense',x.id);markCard(c);void badges();detail(x.name,r=>{
            const mine=list(x.shares).find(s=>s.memberId===user.userId);
            const payer=x.payerId===user.userId;
            const receivable=list(x.shares).filter(s=>s.memberId!==x.payerId&&!s.isSettled).reduce((sum,s)=>sum+expenseCents(s.amount),0);
            card(r,'本笔我的账本',['应承担 '+money(mine?.amount),'已垫付 '+money(payer?x.amount:0),
                '待偿还 '+money(!payer&&!mine?.isSettled?mine?.amount:0),'待收回 '+money(payer?receivable/100:0),
                '关联事务：'+(list(affairs).find(a=>a.id===x.affairId)?.title||'无')]);
            for(const s of list(x.shares))card(r,name(s.memberId),[money(s.amount),s.isSettled?'已结清':'待结清']);
        });}));
        for(const s of list(x.shares).filter(s=>s.memberId===user.userId&&!s.isSettled))ops.append(btn('标记我的分摊已结清',mutate(p+'/shares/'+s.id+'/settle')));
        if(x.creatorId===user.userId&&x.status==='Active'&&!list(x.shares).some(s=>s.isSettled&&s.memberId!==x.payerId))
            ops.append(btn('修改',()=>expenseForm(null,null,x)),btn('删除',remove(p),'danger'));
    },{search:x=>[x.name,name(x.payerId)],filters:[['月份',months.map(x=>[x,x]),(x,m)=>dateText(x.spentAt).startsWith(m)]]});
};
pages.moments=async(root,tools)=>{
    const edit=x=>form(x?'修改时刻':'发布时刻',[field('文字','content','textarea',x?.content||'',[],false),picture()],value=>
        api('student/moments'+(x?'/'+x.id:''),x?'PUT':'POST',{content:value.content,imagePath:value.images[0]||x?.imagePath}));
    tools.append(btn('发布时刻',()=>edit(),'primary'));
    for(const x of list(await api('student/moments'))){
        const c=card(root,x.publisherName,[x.content,dateText(x.publishedAt)]);
        c.append(btn('详情',()=>detail(x.publisherName,r=>{r.append(el('p',x.content));photo(r,x.imagePath);})));
        if(x.publisherId===user.userId)c.append(btn('修改',()=>edit(x)),btn('删除',remove('student/moments/'+x.id),'danger'));
    }
};
pages.rotations=async(root,tools)=>{
    const plan=await api('student/rotations'), ms=await members();
    tools.append(btn('重新发布',()=>form('重新发布轮值',[field('轮值事项','name','text',plan?.name||''),field('开始日期','startDate','date',today()),field('按勾选顺序轮值','memberIds','many',[],choices(ms))],
        x=>api('student/rotations'+(plan?'/'+plan.id:''),plan?'PUT':'POST',x),
        x=>x.memberIds.map(id=>ms.find(m=>m.id===id)?.name).join(' → ')),'primary'));
    if(plan)tools.append(btn('删除安排',remove('student/rotations/'+plan.id),'danger'));
    const tasks=plan?.isEnabled?list(plan.tasks):[], task=tasks.find(t=>t.date===today()), name=id=>ms.find(x=>x.id===id)?.name||'成员';
    const details=el('div');
    const c=plan?card(details,plan.name,[task?'今日轮值：'+name(task.memberId)+' · '+(task.isCompleted?'已完成':'未完成'):'']):details;
    if(task)c.dataset.recordId=task.id;
    if(plan)markCard(c,task?.memberId===user.userId&&!task.isCompleted?'待完成':'');
    if(task)c.append(btn('详情',async()=>{
        if(task.memberId===user.userId){await readRelated('rotation',task.id);void badges();}
        detail(plan.name,r=>{
            r.append(el('p','今日轮值：'+name(task.memberId)),el('p',task.isCompleted?'已完成':'未完成'));
            if(task.memberId===user.userId&&!task.isCompleted)r.append(btn('已完成',async()=>{
                await api('student/rotations/'+plan.id+'/tasks/'+task.id+'/complete','POST');
                modal.close();await show(page);
            },'primary'));
        });
    }));
    const month=el('input');month.type='month';month.value=today().slice(0,7);root.append(month);
    const calendar=el('div',undefined,'calendar');root.append(calendar);
    const render=()=>{calendar.replaceChildren();const [year,m]=month.value.split('-').map(Number);if(!year||!m)return;
        for(const day of ['一','二','三','四','五','六','日'])calendar.append(el('strong',day));
        for(let i=0;i<(new Date(year,m-1,1).getDay()+6)%7;i++)calendar.append(el('i'));
        for(let i=1;i<=new Date(year,m,0).getDate();i++){
            const t=tasks.find(x=>x.date===month.value+'-'+String(i).padStart(2,'0'));
            const date=month.value+'-'+String(i).padStart(2,'0');
            calendar.append(el('span',String(i)+(t?'\n'+name(t.memberId):''),[t?(t.isCompleted?'done':'todo'):'',date===today()?'today':''].join(' ')));
        }};
    month.onchange=render;render();
    if(!plan)details.append(el('p','无','muted centered'));
    root.append(details);
};
pages.resources=async(root,tools)=>{
    const edit=x=>form(x?'修改资源':'发布资源',[field('名称','name','text',x?.name||''),description('说明','description',x?.description||''),
        field('资源类型','type','select',x?.type||'链接',[...new Set(['链接','附件','其他',x?.type].filter(Boolean))].map(type=>[type,type])),
        field('网页链接或附件路径','linkOrPath','text',x?.linkOrPath||'',[],false)],value=>api('student/resources'+(x?'/'+x.id:''),x?'PUT':'POST',value));
    tools.append(btn('发布资源',()=>edit(),'primary'));
    const rows=list(await api('student/resources'));
    filteredCards(root,rows,(target,x)=>{
        const c=card(target,x.name,[x.description,x.type,x.creatorName,dateText(x.createdAt)]);
        const ops=bar(c);ops.append(btn('详情',()=>detail(x.name,r=>r.append(el('p',x.description),el('p',x.linkOrPath||'')))));
        if(/^https?:\/\//i.test(x.linkOrPath||''))ops.append(btn('打开链接',()=>DormLinkNative.openLink(x.linkOrPath)));
        if(x.creatorId===user.userId)ops.append(btn('修改',()=>edit(x)),btn('删除',remove('student/resources/'+x.id),'danger'));
    },{search:x=>[x.name,x.description,x.creatorName],filters:[['资源类型',[...new Set(rows.map(x=>x.type))].map(x=>[x,x]),(x,key)=>x.type===key]]});
};
