async function adminHome(root){
    const [ds,rs,fs,announcements]=await Promise.all([dorms(),api('admin/repairs'),api('admin/feedback'),api('admin/announcements')]);
    card(root,ds[0]?.buildingName||'宿管工作台',[user.name,'宿舍 '+ds.length+' 间 · 学生 '+ds.flatMap(d=>list(d.members)).length+' 人']);
    for(const [key,caption,values,status] of [['repairs','待受理报修',rs,'Pending'],['repairs','处理中报修',rs,'InProgress'],['feedback','待回复反馈',fs,'Pending']]){
        const c=card(root,caption,[String(list(values).filter(x=>x.status===status).length)]);c.append(btn('查看',()=>show(key)));
    }
    for(const [key,caption,rows,title] of [
        ['announcements','近期公告',list(announcements),'title'],
        ['repairs','紧急报修',list(rs).filter(x=>x.urgency==='High'&&x.status!=='Completed'),'location'],
        ['feedback','近期反馈',list(fs),'title']]){
        const c=card(root,caption,rows.length?rows.slice(0,3).map(x=>x[title]):['暂无记录']);
        c.append(btn('查看',()=>show(key)));
    }
}
function memberFields(m={}) {
    const fields=[field('姓名','name','text',m.name||''),field('学号','studentNumber','text',m.studentNumber||''),field('手机号','phoneNumber','tel',m.phoneNumber||'',[],false),field('备注','remark','textarea',m.remark||'',[],false),
        field('入住日期','moveInDate','date',m.moveInAt?dateText(m.moveInAt).slice(0,10):today())];
    if(m.id)fields.push(field('住宿状态','accommodationStatus','text',m.accommodationStatus||'在住'));
    return fields;
}
const moveInPayload=({moveInDate,...student})=>({...student,moveInAt:new Date(moveInDate+'T00:00:00').toISOString()});
function openDorm(d){
    const p='admin/dorms/'+d.id;
    detail(d.buildingName+' '+d.roomNumber,r=>{
        r.append(el('p',d.description||''),el('p','入住 '+list(d.members).length+' / '+d.capacity+' · '+d.status));
        bar(r).append(btn('修改宿舍',()=>form('修改宿舍',[description('简介','description',d.description),field('状态','status','text',d.status)],x=>api(p,'PUT',{...x,dormId:d.id,capacity:d.capacity}))),
            btn('添加成员',()=>form('添加成员',memberFields(),x=>api(p+'/members','POST',{...moveInPayload(x),dormId:d.id}))));
        for(const m of list(d.members)){
            const c=card(r,m.name,[m.studentNumber,m.phoneNumber,m.remark,dateText(m.moveInAt),m.accommodationStatus]);
            bar(c).append(btn('修改',()=>form('修改成员',memberFields(m),x=>api('admin/students/'+m.id,'PUT',{...moveInPayload(x),memberId:m.id}))),
                btn('移除',remove('admin/students/'+m.id+'/dorm'),'danger'));
        }
    });
}
pages.dorms=async(root,tools)=>{
    const ds=await dorms(), selected=new Set();
    tools.append(btn('下载批量模板',()=>DormLinkNative.saveWorkbook('')),
        btn('批量添加宿舍',()=>form('批量添加宿舍',[field('选择 Excel 模板','file','xlsx')],async x=>{
            const workbook=JSON.parse(DormLinkNative.importWorkbook(x.file[0].split(',')[1]));
            if(workbook.error)throw Error(workbook.error);
            await api('admin/dorms/batch','POST',workbook);
        })));
    const fields=[field('宿舍号','roomNumber'),field('楼层','floor','number'),field('简介','description','textarea','',[],false)];
    for(let i=1;i<=4;i++){fields.push(field('成员 '+i+' 姓名','name'+i,'text','',[],false),field('成员 '+i+' 学号','number'+i,'text','',[],false));}
    tools.append(btn('添加宿舍',()=>form('添加宿舍',fields,x=>{
        const students=[];for(let i=1;i<=4;i++){const name=x['name'+i],studentNumber=x['number'+i];if(name||studentNumber){if(!name||!studentNumber)throw Error('姓名和学号须同时填写');students.push({name,studentNumber});}}
        return api('admin/dorms','POST',{roomNumber:x.roomNumber,floor:x.floor,description:x.description,students});
    }),'primary'));
    const boxes=new Map();
    tools.append(btn('全选',()=>{
        const visible=[...boxes].filter(([,box])=>box.isConnected);
        const shouldSelect=visible.some(([id])=>!selected.has(id));
        for(const [id,box] of visible){box.checked=shouldSelect;if(shouldSelect)selected.add(id);else selected.delete(id);}
    }),
        btn('删除所选',()=>{if(!selected.size)throw Error('请选择要删除的宿舍');form('确认删除 '+selected.size+' 间宿舍',[],()=>api('admin/dorms/delete-batch','POST',[...selected]));},'danger'),
        btn('导入记录',async()=>{
            const history=list(await api('admin/dorms/imports'));
            detail('导入记录',r=>{if(!history.length)r.append(el('p','空空如也'));for(const x of history){const c=card(r,dateText(x.importedAt),['宿舍 '+x.dormCount+' · 学生 '+x.studentCount]);c.append(btn('撤回',remove('admin/dorms/imports/'+x.id),'danger'));}});
        }));
    filteredCards(root,ds,(target,d)=>{
        const c=card(target,d.buildingName+' '+d.roomNumber,['楼层 '+d.floor+' · '+list(d.members).length+' / '+d.capacity+' 人',d.status]);
        const box=el('input');box.type='checkbox';boxes.set(d.id,box);box.checked=selected.has(d.id);box.onchange=()=>box.checked?selected.add(d.id):selected.delete(d.id);
        const label=el('label','选中宿舍 ');label.append(box);c.append(label);
        bar(c).append(btn('详情',()=>openDorm(d)),btn('删除',remove('admin/dorms/'+d.id),'danger'));
    },{search:d=>[d.roomNumber],filters:[['楼层',[...new Set(ds.map(d=>d.floor))].sort((a,b)=>a-b).map(x=>[x,x+' 楼']),(d,key)=>String(d.floor)===key]]});
};
pages.students=async(root,tools)=>{
    const rows=list(await api('admin/students')), ds=await dorms();
    tools.append(btn('导出学生账号信息',async()=>DormLinkNative.saveWorkbook(JSON.stringify(await api('admin/students/accounts')))));
    const dorm=x=>ds.find(d=>d.id===x.dormId);
    filteredCards(root,rows,(target,x)=>{
        const d=dorm(x);
        const lines=[x.studentNumber,d?.roomNumber,x.phoneNumber,x.remark,dateText(x.moveInAt),x.accommodationStatus];
        const c=card(target,x.name,lines);
        c.append(btn('详情',()=>detail(x.name,r=>{for(const line of lines.filter(Boolean))r.append(el('p',line));})));
        if(d)c.append(btn('查看宿舍',()=>openDorm(d)));
    },{search:x=>[x.name,x.studentNumber,dorm(x)?.roomNumber],filters:[['宿舍',choices(ds,'roomNumber'),(x,id)=>x.dormId===id]]});
};
pages.violations=async(root,tools)=>{
    const ds=await dorms(), p='admin/violations';
    tools.append(btn('新增记录',()=>form('新增违规记录',[field('宿舍','dormId','select','',choices(ds,'roomNumber')),field('违规类型','type'),description(),field('发生日期','occurredAt','date',today())],x=>api(p,'POST',{...x,occurredAt:new Date(x.occurredAt+'T00:00:00').toISOString()})),'primary'));
    const rows=list(await api(p));
    const room=x=>ds.find(d=>d.id===x.dormId)?.roomNumber;
    filteredCards(root,rows,(target,x)=>{
        const c=card(target,x.type,[room(x),x.description,displayStatus(x.status),dateText(x.occurredAt)]);
        c.append(btn('详情',()=>detail(x.type,r=>r.append(el('p',room(x)),el('p',x.description),el('p',displayStatus(x.status)),el('p',dateText(x.occurredAt))))));
        bar(c).append(btn('修改',()=>form('修改违规记录',[description('情况说明','description',x.description),field('状态','status','select',x.status,[['Pending','待处理'],['Resolved','已处理']])],y=>api(p+'/'+x.id,'PUT',{...y,id:x.id}))),btn('删除',remove(p+'/'+x.id),'danger'));
    },{search:x=>[room(x),x.type,x.description],filters:[statusFilter([['Pending','待处理'],['Resolved','已处理']]),
        ['违规类型',[...new Set(rows.map(x=>x.type))].map(x=>[x,x]),(x,key)=>x.type===key]]});
};
