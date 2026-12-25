pages.hygiene=async(root,tools)=>{
    const p=route('hygiene');
    const unread=admin()?await unreadIds('hygiene'):new Set();
    if(admin())tools.append(btn('发布整改',async()=>form('发布整改',[field('目标宿舍','dormId','select','',choices(await dorms(),'roomNumber')),field('整改事项','title'),description('整改内容','content'),field('整改截止日期','due','date',today()),picture()],x=>api(p,'POST',x)),'primary'));
    const rows=list(await api(p));
    if(!admin()&&rows.length)await api(p+'/read','POST',rows.map(x=>x.id));
    for(const x of rows){
        const c=card(root,x.title,['宿舍 '+x.room,'整改截止 '+(x.due||'未设置')]);
        c.dataset.recordId=x.id;
        const status=bar(c);
        status.append(el('span',x.completedAt?'已完成':'未完成','state-pill '+(x.completedAt?'state-done':'state-pending')));
        if(admin()&&x.overdue&&!x.completedAt)status.append(el('span','超时未整改','state-pill state-pending overdue'));
        if(!admin()&&!x.completedAt)markCard(c,'待完成');
        if(admin()&&unread.has(x.id))markCard(c,'未读');
        const ops=bar(c);ops.append(btn('详情',async()=>{
            if(admin()&&unread.has(x.id)){await readRelated('hygiene',x.id);unread.delete(x.id);markCard(c);void badges();}
            detail(x.title,r=>{
            r.append(el('p',x.content));
            for(const image of list(x.images))photo(r,image);
            if(x.completedAt){r.append(el('p','完成于 '+dateText(x.completedAt)),el('p',x.note||'无备注'));for(const image of list(x.afterImages))photo(r,image);}
            });
        }));
        if(admin())ops.append(btn('删除',remove(p+'/'+x.id),'danger'));
        else if(!x.completedAt)ops.append(btn('已完成',()=>form('提交整改结果',[field('备注','note','textarea','',[],false),picture('images',true)],x2=>{requirePhotos(x2.images);return api(p+'/'+x.id+'/complete','POST',x2); }),'primary'));
    }
};
pages.announcements=async(root,tools)=>{
    const p=route('announcements');
    const rooms=admin()?await dorms():[];
    if(admin())tools.append(btn('发布公告',()=>form('发布公告',[field('标题','title'),description('正文','body'),
        field('接收范围','scope','select','specific',[['specific','指定宿舍'],['all','全部宿舍']]),
        field('指定宿舍','dormIds','many',[],choices(rooms,'roomNumber'))],x=>{
        if(x.scope==='specific'&&!x.dormIds.length)throw Error('请选择至少一间宿舍，或明确选择全部宿舍。');
        return api(p,'POST',{title:x.title,body:x.body,dormIds:x.dormIds,allDorms:x.scope==='all'});
    }),'primary'));
    filteredCards(root,list(await api(p)),(target,x)=>{
        const c=card(target,x.title,[x.publisherName,dateText(x.publishedAt)]);
        if(!admin()&&!x.isRead)markCard(c,'未读');
        const ops=bar(c);ops.append(btn('详情',async()=>{
            const data=await api(p+'/'+x.id);
            if(!admin()){await api(p+'/'+x.id+'/read','POST');x.isRead=true;markCard(c);await readRelated('announcement',x.id);void badges();}
            detail(x.title,r=>{
                r.append(el('p',x.body),el('p',x.publisherName+' · '+dateText(x.publishedAt)));
                if(admin())r.append(el('p','已读 '+data.readCount+' / '+data.recipientCount),
                    el('p','接收宿舍：'+list(data.dormIds).map(id=>rooms.find(d=>d.id===id)?.roomNumber||'—').join('、')));
            });
        }));
        if(admin())ops.append(btn('删除',remove(p+'/'+x.id),'danger'));
    },{search:x=>[x.title],filters:admin()?[]:[['阅读状态',[['unread','未读'],['read','已读']],(x,key)=>x.isRead===(key==='read')]]});
};
pages.repairs=async(root,tools)=>{
    const p=route('repairs');
    const unread=await unreadIds('repair');
    if(!admin())tools.append(btn('新增报修',()=>form('新增故障报修',[field('故障位置','location'),description('问题描述'),field('紧急程度','urgency','select','Normal',[['Low','低'],['Normal','普通'],['High','高']]),picture()],x=>api(p,'POST',{...x,faultType:'一般故障',imagePath:x.images[0]})),'primary'));
    const rooms=admin()?await dorms():[];
    const room=x=>rooms.find(d=>d.id===x.dormId);
    const studentName=x=>list(room(x)?.members).find(m=>m.id===x.studentId)?.name;
    const urgency={Low:0,Normal:1,High:2};
    filteredCards(root,list(await api(p)),(target,x)=>{
        const path=p+'/'+x.id,c=card(target,x.location,[room(x)?.roomNumber,studentName(x),x.description,
            (x.status==='Pending'?'待受理':displayStatus(x.status))+' · '+displayStatus(x.urgency),dateText(x.submittedAt)]);
        if((admin()||x.status==='Completed')&&unread.has(x.id))markCard(c,'未读');
        const ops=bar(c);ops.append(btn('详情',async()=>{
            const data=await api(path);
            if(!admin()||unread.has(x.id)){await readRelated('repair',x.id);unread.delete(x.id);markCard(c);void badges();}
            detail(x.location,r=>{
                r.append(el('p',x.description),el('p','紧急程度：'+displayStatus(x.urgency)),
                    el('p','最近更新：'+dateText(x.updatedAt)),el('p','处理说明：'+(x.managerNote||'暂无')));
                photo(r,x.imagePath);
                for(const step of list(data.progress))card(r,step.managerName,[step.note,dateText(step.createdAt)]);
            });
        }));
        if(admin()&&x.status==='Pending')ops.append(btn('受理',mutate(path+'/accept'),'primary'));
        if(admin()&&x.status==='InProgress')ops.append(
            btn('记录进展',()=>form('记录处理进展',[description('处理说明','note')],change=>api(path+'/progress','POST',change))),
            btn('完成报修',()=>form('确认完成报修',[],()=>api(path+'/complete','POST')),'primary'));
        if(!admin()&&x.status==='Pending')ops.append(btn('删除',remove(path),'danger'));
    },{search:admin()?x=>[room(x)?.roomNumber,x.location,studentName(x)]:undefined,
        filters:[statusFilter([['Pending','待受理'],['InProgress','处理中'],['Completed','已完成']])],
        sort:admin()?[['提交时间',(a,b)=>Date.parse(b.submittedAt)-Date.parse(a.submittedAt)],
            ['紧急程度',(a,b)=>urgency[b.urgency]-urgency[a.urgency]||Date.parse(b.submittedAt)-Date.parse(a.submittedAt)]]:undefined});
};
pages.feedback=async(root,tools)=>{
    const p=route('feedback');
    const unread=await unreadIds('feedback');
    if(!admin())tools.append(btn('新增反馈',()=>form('新增意见反馈',[field('标题','title'),field('反馈类型','type','select','建议',[['建议','建议'],['设施','设施'],['其他','其他']]),description('详细内容','content'),picture()],x=>api(p,'POST',{...x,imageDataUrl:x.images[0]})),'primary'));
    const rooms=admin()?await dorms():[];
    const room=x=>rooms.find(d=>d.id===x.dormId);
    const studentName=x=>list(room(x)?.members).find(m=>m.id===x.studentId)?.name;
    filteredCards(root,list(await api(p)),(target,x)=>{
        const path=p+'/'+x.id,c=card(target,x.title,[x.type,room(x)?.roomNumber,studentName(x),x.status==='Pending'?'待回复':displayStatus(x.status),dateText(x.submittedAt)]);
        if((admin()||x.status==='Replied')&&unread.has(x.id))markCard(c,'未读');
        const ops=bar(c);ops.append(btn('详情',async()=>{
            const full=await api(path);if(!admin()||unread.has(x.id)){await readRelated('feedback',x.id);unread.delete(x.id);markCard(c);void badges();}
            detail(x.title,r=>{
                r.append(el('p',full.content),el('p',full.managerReply?'宿管回复：'+full.managerReply:'暂无回复'));
                if(full.repliedAt)r.append(el('p','回复时间：'+dateText(full.repliedAt)));
                photo(r,full.imageDataUrl);
            });
        }));
        if(x.status==='Pending'){
            if(admin())ops.append(btn('回复',()=>form('回复反馈',[description('回复内容','content')],x2=>api(path+'/reply','POST',x2)),'primary'));
            else ops.append(btn('删除',remove(path),'danger'));
        }
    },{search:admin()?x=>[x.title,x.type,room(x)?.roomNumber,studentName(x)]:undefined,
        filters:[statusFilter([['Pending','待回复'],['Replied','已回复']])]});
};
