"""Tests use real game data in memory only. All writes target synthetic temporary files."""
from studio import *
import tempfile
root=Path(js(read(HOME.parent/'game.json'))['game'])/'SPT_Runtime'
class FixtureStudio(Studio):
    def load_users(self):
        name='a'*24+'.json'
        self.users[name]='模拟角色'
        data=js(read(self.rt/DB/'templates/items.json'))
        stash_tpl=next(identifier for identifier,record in data.items() if data.get(record.get('_parent'),{}).get('_name')=='Stash'
            and any(grid['_name']=='hideout' and grid['_props']['cellsH']==10 and grid['_props']['cellsV']>=20 for grid in record['_props'].get('Grids',[])))
        stash='b'*24
        entries=[dict(_id=stash,_tpl=stash_tpl)]
        for index,identifier in enumerate(('5449016a4bdc2d6f028b456f','54527a984bdc2d4e668b4567','5447a9cd4bdc2dbd208b4567')):
            entries.append(dict(_id=str(index+1)*24,_tpl=identifier,slotId='hideout',parentId=stash,location=dict(x=0,y=index,r=0)))
        for index,slot in enumerate(('mod_pistol_grip','mod_magazine')):
            entries.append(dict(_id=str(index+4)*24,parentId='3'*24,slotId=slot,_tpl=('55d4b9964bdc2d1d4e8b456e','55d4887d4bdc2d962f8b4570')[index]))
        health=dict(Energy=dict(Current=24,Maximum=100),Hydration=dict(Current=44,Maximum=100),
            BodyParts={part:dict(Health=dict(Current=10,Maximum=35)) for part in BODY})
        person=dict(Info=dict(Level=1,Experience=0,SavageLockTime=0,Nickname='模拟角色'),Health=health,
            Inventory=dict(stash=stash,items=entries),Skills=dict(Common=[dict(Id='Endurance',Progress=0)]),TradersInfo={})
        previous=dict(_id=SYSTEM,type=7,new=2,attachmentsNew=1,pinned=True,messages=[dict(text='旧消息')])
        fake=dict(characters=dict(pmc=person,scav=dict(untouched=True)),dialogues={SYSTEM:previous})
        self.docs[PRO+name]=fake
        self.raw[PRO+name]=enc(fake).encode()
s=FixtureStudio(root); n=0
def ok(valid,message):
    global n
    assert valid,message
    n+=1;print("PASS",message)
def refused(func,message):
    try:func()
    except (ValueError,PermissionError):ok(True,message);return
    raise AssertionError(message)
ok({'weather/acceleration','pmc/difficulty','bot/maxBotCap.default'}<=s.fields.keys(),'version-specific config schema')
ok(not any(s.links[k][0].startswith(DB) for k in s.fields),'database excluded from edits')
ok(len(s.goods)>5000 and all((x['id']in s.goods)==(not x['reason']) for x in s.catalog),'offline item catalog')
ok(s.levels[:3]==[0,1000,4017],'level experience thresholds')
for name,values in s.presets.items():
    try:plans,view=s.prepare(values,[])
    except ValueError as e:
        if str(e)=='没有实际变化。':continue
        raise
    for filename,plan in plans.items():
        old=s.raw[filename];delta=plan['steps'][0];new=transform(old,delta)
        assert transform(new,delta,True)==old
    ok(len(view['changes'])>0,'preset reversible in memory '+name)
level='p/characters.pmc.Info.Level';exp='p/characters.pmc.Info.Experience'
a=next(k for k in s.stacks if s.fields[k]['kind']=='bool' and s.fields[k]['value']=='关闭')
b=next(k for k in s.stacks if s.fields[k]['group']=='货币堆叠')
skill=next(k for k in s.fields if s.fields[k]['tag']=='技能点数')
tid='5449016a4bdc2d6f028b456f'
plans,view=s.prepare({level:'24',a:'开启',b:'1234',skill:'2250'},[dict(id=tid,qty=3000010),dict(id='54527a984bdc2d4e668b4567',qty=88,fir=True)])
out=js(transform(s.raw[s.profile],plans[s.profile]['steps'][0]))
pmc=out['characters']['pmc']
ok(pmc['Info']['Level']==24 and pmc['Info']['Experience']==s.levels[23],'level to XP')
ok(pmc['Inventory']['items'][s.stacks[a]]['upd']['SpawnedInSession'],'missing inventory metadata inserted')
ok(pmc['Inventory']['items'][s.stacks[b]]['upd']['StackObjectsCount']==1234,'currency amount')
ok(get(out,s.links[skill][1])==2250,'skill progression')
items=pmc['Inventory']['items'][len(s.inv['items']):]
ok(len(items)==6 and len(set(i['_id'] for i in items))==6,'distinct IDs and stack splitting')
ok(len({(i['location']['x'],i['location']['y'])for i in items})==6 and all(i['location']['y']>=s.start for i in items),'empty cells only')
ok(all(i['upd'].get('SpawnedInSession') for i in items if i['_tpl']!=tid),'new item found-in-raid flag')
ok(out['characters']['scav']==s.docs[s.profile]['characters']['scav'],'other character unchanged')
p,v=s.prepare({exp:'1000'},[]);ok(js(transform(s.raw[s.profile],p[s.profile]['steps'][0]))['characters']['pmc']['Info']['Level']==2,'XP to level')
refused(lambda:s.prepare({level:'5',exp:'1'},[]),'ambiguous level edits')
refused(lambda:s.prepare({skill:'99999'},[]),'skill limit enforced')
refused(lambda:s.prepare({skill:'NaN'},[]),'nonfinite values refused')
refused(lambda:s.prepare({'../bad':'1'},[]),'unknown keys blocked')
refused(lambda:s.prepare({b:'50000000'},[]),'stack limit enforced')
refused(lambda:s.prepare({},[{'id':tid,'qty':(s.room+1)*1000000}]),'overfull stash blocked')
refused(lambda:s.prepare({},[{'id':'unknown','qty':1}]),'unknown items blocked')
refused(lambda:s.prepare({s.pairs[0][0]:'60',s.pairs[0][1]:'20'},[]),'range ordering')
refused(lambda:s.prepare({k:'0' for k in s.fields if 'weatherPresetWeight.default.' in k},[]),'zero weather weights blocked')
refused(lambda:movepath(root,'../Launcher.exe'),'illegal output path refused')
def verify_inventory():
    for identifier in s.goods:
        parcel=s.grant([dict(id=identifier,qty=1)],'c'*24)
        known={'c'*24}
        for part in parcel:
            assert part['parentId'] in known and part['_id'] not in known
            known.add(part['_id'])
        if s.kinds[identifier]=='AmmoBox':
            assert sum(part['upd']['StackObjectsCount'] for part in parcel[1:])==s.goods[identifier]['StackSlots'][0]['_max_count']
            assert all(part['upd']['StackObjectsCount']<=s.items[part['_tpl']]['_props']['StackMaxSize'] for part in parcel[1:])
        if s.items[identifier].get('_name') in ('weapon_theakguy_ak50_127x99','weapon_x_products_x17_scar_17_762x51'):
            for part in parcel:
                installed={child['slotId']for child in parcel if child.get('parentId')==part['_id']}
                assert all(not slot.get('_required') or slot['_name'] in installed for slot in s.items[part['_tpl']]['_props'].get('Slots',[]))
    ok(len(s.goods)>=5078,'all available templates built with valid parent references and ammo stacks')
    ok(any(s.items[identifier].get('_name')=='item_key_labs_weapon_test' for identifier in s.goods),'weapon testing room key available')
    refused(lambda:s.grant([dict(id=next(iter(s.disabled)),qty=1)]),'restricted templates rejected')
    chosen=next(row for row in s.stockRows if row['children']>=2 and not row['reason'])
    target=chosen['uid'];removed=s.removable[target]
    weapon=next(identifier for identifier in s.goods if s.kinds[identifier]=='AssaultRifle' and identifier in s.bundles)
    crate=next(identifier for identifier in s.goods if s.kinds[identifier]=='AmmoBox')
    orders=[dict(id=weapon,qty=2,fir=True),dict(id=crate,qty=1)]
    letter=dict(text='来领取补给吧！',hours=48,items=orders)
    operation=({b:'4321'},[dict(id=tid,qty=135)],[target],letter)
    plans,preview=s.prepare(*operation)
    ok(s.prepare(*operation)[1]==preview and preview['mailed']==3 and preview['removed']==len(removed),'stable mixed operation preview')
    plan=plans[s.profile];original=s.raw[s.profile]
    history=History(root,HOME,lambda:None)
    result=history.convert(original,plan,False)
    ok(history.convert(result,plan,True)==original,'mixed deletion, addition, stack and mail reversible byte for byte')
    out=js(result);after=get(out,BAG)
    ok({row['_id']for row in after[:-1]}==set(s.byid)-removed and after[-1]['upd']['StackObjectsCount']==135,'entire equipment subtree removed and no other items dropped')
    thread=out['dialogues'][SYSTEM];before=s.doc(s.profile).get('dialogues',{}).get(SYSTEM,{})
    ok(thread['messages'][:-1]==before.get('messages',[]) and all(thread[key]==before.get(key,0)+1 for key in ('new','attachmentsNew')),'old mail and unread counters preserved')
    message=thread['messages'][-1];items=message['items'];cargo=items['data']
    ok(message['type']==7 and message['uid']==SYSTEM and message['maxStorageTime']==172800 and not message['rewardCollected'] and message['hasRewards'],'local gift header and expiration')
    ok(all(part['slotId']=='main' and 'location'not in part for part in cargo if part['parentId']==items['stash']),'mail root slot does not use stash coordinates')
    ok(len({part['_id']for part in cargo+after})==len(cargo+after) and all(part['upd']['SpawnedInSession'] for part in cargo if part['_tpl']!=crate and part.get('slotId')!='cartridges'),'distinct parcel identifiers and FIR attachments')
    refused(lambda:s.prepare({},[],[s.inv['stash']]),'stash root cannot be deleted')
    refused(lambda:s.prepare({},[],[target,target]),'duplicate removal refused')
    refused(lambda:s.prepare({b:'4321'},[],[s.inv['items'][s.stacks[b]]['_id']]),'simultaneous edit and deletion refused')
    for change in (dict(hours=721),dict(text='   '),dict(text='<b>'),dict(items=[]),dict(items=[dict(id=weapon,qty=81)])):
        refused(lambda:s.prepare({},[],[],dict(letter,**change)),'invalid message or parcel rejected')
    for size in range(2,8):
        raw=json.dumps(list(range(size)),indent=2).encode()
        for mask in range(1,(1<<size)-1):
            indices=DropRows(index for index in range(size) if mask & (1<<index))
            patch=make_patch(raw,{():indices});result=transform(raw,patch)
            assert js(result)==[value for value in range(size) if value not in indices] and transform(result,patch,True)==raw
    ok(True,'first, last, middle and noncontiguous JSON removals exactly restored')
verify_inventory()
def plan_for(data,val):
    p=make_patch(data,{('数值',):val})
    return dict(a=sha(data),b=sha(transform(data,p)),steps=[p],undo=False)
with tempfile.TemporaryDirectory(prefix='模拟 测试 ',dir=HOME/'checks') as folder:
    folder=Path(folder);rt=folder/'SPT_Runtime';home=folder/'管理工具';home.mkdir()
    f1=CFG+'insurance.json';f2=CFG+'weather.json';who='9'*24+'.json';pf=PRO+who
    files=[f1,f2,pf]
    initial=b'\xef\xbb\xbf'+('{\r\n  "数值" : 1.000, "note":"原始数据，保留格式" \r\n}\r\n').encode()
    for fn in files:
        (rt/fn).parent.mkdir(exist_ok=True,parents=True);(rt/fn).write_bytes(initial)
    h=History(rt,home,lambda:None)
    def build(val,names):return {fn:plan_for(read(rt/fn),val)for fn in names}
    def same():return all(read(rt/f)==initial for f in files)
    h.commit(build(13,files),{});h.commit(build(17,[f1]),{})
    ok(js(read(rt/f1))['数值']==17 and len(h.report(who))==3,'multi-file commit / Chinese and spaced paths')
    h.undo(who);ok(read(rt/pf)==initial and js(read(rt/f2))['数值']==13,'independent profile undo')
    h.undo('rules',True);ok(same(),'all rules restored with BOM, CRLF and exact numeric literals')
    h.commit(build(24,files),{});h.undo('rules');ok(read(rt/f1)==initial and read(rt/pf)!=initial,'rules-only undo')
    h.undo(who);ok(same(),'last profile undo')
    hits=[0]
    def fail():
        hits[0]+=1
        if hits[0]==3:raise PermissionError('synthetic failure')
    h.idle=fail
    refused(lambda:h.commit(build(3,files),{}),'injected failure during write')
    ok(same() and not h.pending.exists(),'automatic rollback on failure')
    h.idle=lambda:None
    plans=build(8,files);job={'index':h.index(),'next':{'rules':['e'*32]},'files':plans}
    store(h.pending,job);(rt/f1).write_bytes(h.convert(initial,plans[f1],False))
    h.recover();ok(same() and not h.pending.exists(),'interrupted write recovery')
    store(h.pending,job)
    for f in files:(rt/f).write_bytes(h.convert(initial,plans[f],False))
    (rt/f1).write_text('{"outside":true}')
    refused(h.recover,'rollback preflight catches a late external conflict')
    ok(h.pending.exists() and js(read(rt/f2))['数值']==8 and js(read(rt/pf))['数值']==8,'pending remains and all other files retained before rollback')
    (rt/f1).write_bytes(initial);h.recover()
    ok(same() and not h.pending.exists(),'recovery retries without touching restored files')
    plans=build(22,files);oldindex=h.index();h.commit(plans,{})
    store(h.pending,{'index':oldindex,'next':h.index(),'files':plans})
    h.recover()
    ok(not h.pending.exists() and all(js(read(rt/f))['数值']==22 for f in files),'already-committed journal is cleared without replay')
    key=h.index()['rules'][-1];archive=h.tx/(key+'.json');valid=read(archive);archive.write_text('broken')
    ok(h.report(who)==[] and h.damaged==2,'broken history batch cannot prevent unrelated UI loading')
    refused(lambda:h.undo('rules'),'damaged undo batch rejected without writes')
    archive.write_bytes(valid);h.undo(who);h.undo('rules')
    ok(same(),'valid historical batch becomes usable again after repair')
    h.commit(build(9,files),{});(rt/f1).write_text('{"external":true}')
    refused(lambda:h.undo('rules',True),'external change detected before rollback')
    ok(js(read(rt/f1))['external'] and js(read(rt/f2))['数值']==9,'no partial rollback after external change')
print(n,'checks passed')
