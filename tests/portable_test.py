"""End-to-end backend test with no user game data or copied game files."""
from pathlib import Path
import hashlib,json,tempfile,zipfile,subprocess,sys,os
base=Path(__file__).resolve().parents[2]
tag='SPT-Workshop-5.0.0-48982-Win64'
archive='SPT-Workshop-v3.3.0-5.0.0-48982-Win64.zip'
def dump(path,obj):
    path.parent.mkdir(parents=True,exist_ok=True);path.write_bytes(json.dumps(obj,indent=2).encode())
with tempfile.TemporaryDirectory(dir=base/'checks',prefix='工坊 首次运行 ')as temp:
    parent=Path(temp)
    print('Fixture volume',parent.drive)
    with zipfile.ZipFile(base/archive)as z:z.extractall(temp)
    tool=parent/tag;game=parent/'首发 游戏';rt=game/'SPT_Runtime'
    dump(tool/'game.json',dict(build='5.0.0-48982',game=str(game)))
    cfg=rt/'SPT_Data/configs';db=rt/'SPT_Data/database'
    dump(cfg/'core.json',{'compatibleTarkovVersion':'1.3.5.1.48982'})
    for item in 'inraid insurance lostondeath location pmc bot health scavcase repair weather hideout quest trader ragfair inventory btrdelivery'.split():
        dump(cfg/(item+'.json'),{})
    dump(cfg/'trader.json',{'updateTime':[]})
    dump(cfg/'bot.json',{'maxBotCap':{'default':18}})
    dump(cfg/'insurance.json',{'returnChancePercent':{}})
    dump(cfg/'quest.json',{'repeatableQuests':[]})
    dump(cfg/'weather.json',{'acceleration':7,'weather':{'weatherPresetWeight':{'default':{'SUNNY':50}}}})
    dump(db/'globals.json',{'config':{'exp':{'level':{'exp_table':[{'exp':0},{'exp':1000},{'exp':3000}]}},'SavagePlayCooldown':1500}})
    def call(cmd,bom=False,**other):
        p=subprocess.run([str(tool/'Tuner/runtime/python.exe'),'-I','-B','-X','utf8',str(tool/'Tuner/src/studio.py')],cwd=parent,
          input=json.dumps({'cmd':cmd,**other}).encode('utf-8-sig' if bom else 'utf-8'),capture_output=True,timeout=30)
        assert p.returncode==0,p.stderr
        res=json.loads(p.stdout)
        if res.get('error'):raise ValueError(res['error'])
        return res
    def disk():return {str(p):p.read_bytes() for p in rt.rglob('*.json')}
    def verify_apps():
        for name in ['SPT-ModManager.exe','应急停用.exe']:
            p=subprocess.run([str(tool/name),'--check'],cwd=parent,timeout=25)
            if p.returncode:
                for f in tool.rglob('error.txt'):print(f.read_text(encoding='utf-8'))
                raise AssertionError(name+' failed')
    def stub(path,version,product=''):
        source=parent/'fake-version.cs'
        source.write_text('[assembly:System.Reflection.AssemblyProduct("'+product+'")][assembly:System.Reflection.AssemblyFileVersion("'+version+'")] class Empty {static void Main(){}}',encoding='utf8')
        compiler=Path(os.environ['SystemRoot'])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
        subprocess.run([str(compiler),'/nologo','/target:winexe','/out:'+str(path),str(source)],check=True,cwd=parent)
    stub(game/'EscapeFromTarkov.exe','1.3.5.48982')
    for role in ['Server','Launcher']:
        dll=rt/('SPT.'+role+'.dll')
        stub(dll,'5.0.0.0','SPT.'+role)
        dll.rename(rt/(role+'.exe'))
    plugin=game/'BepInEx/plugins/sptushonka/SPTushonka.Core.dll'
    plugin.parent.mkdir(parents=True);plugin.write_bytes(b'fixture')
    def identity(path):
        stat=path.stat();return f'{stat.st_dev & 0xffffffff:08X}{stat.st_ino & 0xffffffffffffffff:016X}'
    pin=identity(game)+identity(rt)
    dump(tool/'installation.id',pin);dump(tool/'game.json',dict(build='5.0.0-48982',game=str(game),identity=pin))
    dump(tool/'game.json',dict(build='5.0.0-48982',game=str(parent/'missing-game'),identity=pin))
    assert subprocess.run([str(tool/'SPT-ModManager.exe'),'--check'],cwd=parent,timeout=12).returncode!=0
    dump(tool/'game.json',dict(build='5.0.0-48982',game=str(game),identity=pin))
    print('PASS invalid game binding refused')
    before=disk();verify_apps()
    assert not (rt/'user').exists() and before==disk()
    print('PASS production executables load an empty installation without writing to game')
    def idle_check(accepted):
        result=subprocess.run([str(tool/'SPT-ModManager.exe'),'--idle'],cwd=parent,timeout=12)
        assert (result.returncode==0)==accepted, (accepted,result.returncode)
    (rt/'Server.exe').rename(rt/'SPT.Server.exe')
    idle_check(True)
    (rt/'Launcher.exe').rename(rt/'SPT.Launcher.exe')
    verify_apps()
    (rt/'SPT.Server.exe').rename(rt/'MyLocalServer.exe')
    (rt/'SPT.Launcher.exe').rename(rt/'CustomLauncher.exe')
    idle_check(True)
    (rt/'Backup.exe').write_bytes((rt/'MyLocalServer.exe').read_bytes())
    idle_check(False)
    (rt/'Backup.exe').rename(rt/'SPT.Server.exe')
    idle_check(True)
    (rt/'SPT.Server.exe').unlink()
    (rt/'MyLocalServer.exe').rename(rt/'Server.disabled')
    stub(rt/'Server.exe','5.0.0.0','Unrelated')
    idle_check(False)
    stub(rt/'Server.exe','5.0.1.0','SPT.Server')
    idle_check(False)
    (rt/'Server.exe').unlink()
    (rt/'Server.disabled').rename(rt/'Server.exe')
    (rt/'CustomLauncher.exe').rename(rt/'Launcher.exe')
    print('PASS standard, short, mixed and renamed hosts; ambiguous, unrelated and incompatible hosts refused')
    state=call('load')
    assert call('load',bom=True)['fp']==state['fp']
    assert not state['who'] and state['fields']
    print('PASS clean install with no profiles in Unicode path')
    assert all(not f['id'].startswith('globals/') for f in state['fields'])
    request={'fp':state['fp'],'values':{'weather/acceleration':'4','bot/maxBotCap.default':'20'}}
    result=call('preview',**request)
    assert len(result['changes'])==2 and before==disk()
    try:call('apply',digest='incorrect',**request)
    except ValueError:pass
    else:raise AssertionError('accepted stale preview')
    assert before==disk()
    print('PASS preview read only and rejected unconfirmed changes')
    call('apply',digest=result['digest'],**request)
    assert json.loads((cfg/'weather.json').read_bytes())['acceleration']==4
    assert json.loads((db/'globals.json').read_bytes())['config']['SavagePlayCooldown']==1500
    assert json.loads((cfg/'bot.json').read_bytes())['maxBotCap']['default']==20
    assert len(call('load')['history'])==1
    call('undo',side='rules',whole=True)
    assert disk()==before
    print('PASS confirmed multi-file edit and full byte-for-byte restore')
    # Simulate a legacy mixed batch using the packaged Python and real dispatch.
    legacy='b'*32
    record=dict(id=legacy,files={},when='2026-12-24',titles={'rules':['旧版设置']})
    for file,old,new in [(db/'globals.json','1500','120'),(cfg/'weather.json','7','4')]:
        raw=file.read_bytes()
        pos=raw.decode().index(old)
        changed=raw.replace(old.encode(),new.encode(),1)
        record['files'][file.relative_to(rt).as_posix()]=dict(a=hashlib.sha256(raw).hexdigest(),
            b=hashlib.sha256(changed).hexdigest(),steps=[[[pos,old,new,pos]]],undo=False)
        file.write_bytes(changed)
    dump(tool/'Tuner/history'/(legacy+'.json'),record)
    dump(tool/'Tuner/state.json',dict(rules=[legacy]))
    assert call('load')['databaseFiles']==['SPT_Data/database/globals.json']
    call('restore_database')
    assert (db/'globals.json').read_bytes()==before[str(db/'globals.json')]
    assert json.loads((cfg/'weather.json').read_bytes())['acceleration']==4
    assert not call('load')['databaseFiles']
    call('undo',side='rules',whole=True)
    assert disk()==before
    print('PASS legacy database repair preserves configs and remaining undo')
    name='a'*24+'.json';profile=rt/'user/profiles'/name
    stash='b'*24;stashTpl='c'*24;tid='5449016a4bdc2d6f028b456f'
    health={'BodyParts':{n:{'Health':{'Current':10,'Maximum':35}}for n in 'Head Chest Stomach LeftArm RightArm LeftLeg RightLeg'.split()},'Energy':{'Current':30,'Maximum':100},'Hydration':{'Current':50,'Maximum':100}}
    dump(profile,{'characters':{'pmc':{'Info':{'Nickname':'Demo','Level':1,'Experience':0,'SavageLockTime':0},'Health':health,
        'Skills':{'Common':[{'Id':'Endurance','Progress':0}]},'Inventory':{'stash':stash,'items':[{'_id':stash,'_tpl':stashTpl}]},'TradersInfo':{}}}})
    dump(db/'templates/items.json',{stashTpl:{'_props':{'Grids':[{'_name':'hideout','_props':{'cellsH':10,'cellsV':10}}]}},'money':{'_name':'Money'},tid:{'_type':'Item','_parent':'money','_props':{'Width':1,'Height':1,'StackMaxSize':1000000}}})
    dump(db/'locales/global/ch.json',{tid+' Name':'卢布'})
    dump(db/'templates/handbook.json',{'Items':[{'Id':tid}]})
    example=json.loads(profile.read_bytes())
    example['characters']['pmc']['Quests']=[dict(qid='task',status=2)]
    example['characters']['scav']=dict(Info=dict(Nickname='Scav',Level=1,Experience=0),Health=health)
    person=example['characters']['pmc']
    person['Info'].update(PrestigeLevels=dict(regular=1,pve=0),PrestigeLevel=1,SelectedPrestigeGameMode='regular')
    person.update(BattlePassProgress={'demo':dict(obtainedRewardIds=['a'])}, BattlePassUniversalDocumentBalance=0,
                  battlePassDocumentLimitData=dict(demo=dict(totalLimit=30,remainingLimit=1,refreshTime=50)))
    person['Skills']['Common'].extend([dict(Id='FirstAid',Progress=10),dict(Id='BotReload',Progress=1)])
    dump(db/'templates/prestige.json',dict(elements=[dict(id='a'),dict(id='b')]))
    dump(db/'season/battlePass.json',dict(battlePasses=dict(demo=dict(pages=[dict(rewards=[dict(id='a',cost=3),dict(id='b',cost=7)])]))))
    dump(profile,example)
    dump(db/'templates/quests.json',dict(task=dict(
        rewards=dict(Success=[dict(type='Item',value=500,items=[dict(_id='reward',_tpl=tid,upd=dict(StackObjectsCount=500))])]),
        conditions=dict(AvailableForFinish=[
        dict(id='cond',conditionType='HandoverItem',value=100,target=[tid])]))))
    before=disk()
    import shutil
    if not (tool/'Optional').exists():shutil.copytree(base/'Optional',tool/'Optional')
    helper=tool/'TestHost.exe'
    assert not (tool/'SPT-Tuner.exe').exists()
    shutil.copyfile(base/'checks'/'IntegratedTests.exe',helper)
    try:
        proc=subprocess.run([str(helper)],cwd=parent,capture_output=True,timeout=60)
    except subprocess.TimeoutExpired as exc:
        print((exc.stdout or b'').decode('utf8','replace'),(exc.stderr or b'').decode('utf8','replace'))
        raise
    print(proc.stdout.decode('utf8','replace').strip())
    if proc.returncode:
        print(proc.stderr.decode('utf8','replace'))
        raise AssertionError('integrated writes failed')
    assert disk()==before
    helper.unlink()
    state=call('load')
    assert state['passCost']==7
    edit=dict(who=name,fp=state['fp'],values={'p/characters.scav.Info.Nickname':'新角色',
        'p/characters.scav.Info.Level':'2','p/characters.pmc.Info.PrestigeLevels.pve':'2',
        'p/characters.pmc.BattlePassUniversalDocumentBalance':'7',
        'p/characters.pmc.battlePassDocumentLimitData.demo.remainingLimit':'30'})
    plan=call('preview',**edit)
    assert disk()==before
    call('apply',digest=plan['digest'],**edit)
    updated=json.loads(profile.read_bytes())['characters']
    assert updated['scav']['Info']==dict(Nickname='新角色',Level=2,Experience=1000)
    assert updated['pmc']['Info']['Level']==1 and updated['pmc']['Info']['PrestigeLevels']==dict(regular=0,pve=2)
    assert updated['pmc']['battlePassDocumentLimitData']['demo']==dict(totalLimit=30,remainingLimit=30,refreshTime=50)
    assert updated['pmc']['BattlePassUniversalDocumentBalance']==7
    call('undo',who=name,side=name,whole=False)
    assert disk()==before
    print('PASS Scav, PMC prestige, document limit, balance and exact undo')
    req_task=dict(who=name,fp=state['fp'],task=dict(id='task',code=4,sync=True))
    preview=call('preview',**req_task)
    assert disk()==before and preview['stacks']==1
    call('apply',digest=preview['digest'],**req_task)
    updated=call('load',who=name)
    assert updated['tasks'][0]['paid'] and updated['stock'][0]['qty']==500
    assert not updated['materials']['rows']
    post_task=disk()
    try:call('undo',side=name,whole=False)
    except ValueError as exc:assert '还原目标无效' in str(exc)
    else:raise AssertionError('unbound profile undo accepted')
    assert disk()==post_task
    call('undo',who=name,side=name,whole=False)
    assert disk()==before
    print('PASS quest completion, exact reward amount, material refresh and byte-for-byte undo')
    state=call('load')
    request={'who':name,'fp':state['fp'],'values':{'p/characters.pmc.TarCoinBalance':'12345',
             'p/characters.pmc.Inventory.currencyTotal.'+tid:'1200000'}}
    view=call('preview',**request)
    assert disk()==before and view['stacks']==2
    call('apply',digest=view['digest'],**request)
    pmc=json.loads(profile.read_bytes())['characters']['pmc']
    tc=next(f for f in call('load',who=name)['fields'] if f['id']=='p/characters.pmc.TarCoinBalance')
    assert tc['original']=='0' and tc['value']=='12345'
    assert pmc['TarCoinBalance']==12345 and 'currencyTotal' not in pmc['Inventory']
    assert [x['upd']['StackObjectsCount'] for x in pmc['Inventory']['items'][1:]]==[1000000,200000]
    call('undo',who=name,side=name,whole=False)
    assert disk()==before
    print('PASS currency preview, split, TC and exact undo')
    state=call('load')
    request={'who':name,'fp':state['fp'],'values':{'weather/acceleration':'2','p/characters.pmc.Info.Level':'3'},'cart':[{'id':tid,'qty':1800000,'fir':False}]}
    view=call('preview',**request);assert view['character'] and view['stacks']==2
    call('apply',digest=view['digest'],**request)
    char=json.loads(profile.read_bytes())['characters']['pmc']
    assert char['Info']['Experience']==4000 and len(char['Inventory']['items'])==3
    call('undo',who=name,side=name,whole=False)
    assert profile.read_bytes()==before[str(profile)] and before!=disk()
    call('undo',side='rules',whole=False)
    assert disk()==before
    print('PASS mock profile level and item insert, independent undo, original bytes restored')
    second='b'*24+'.json';secondfile=profile.with_name(second)
    data=json.loads(profile.read_bytes());data['characters']['pmc']['Info']['Nickname']='第二位 玩家'
    dump(secondfile,data);(profile.parent/('c'*24+'.json')).write_text('broken')
    state=call('load',who=second)
    assert len(state['users'])==2 and state['who']==second and state.get('warning')
    request={'who':second,'fp':state['fp'],'values':{'p/characters.pmc.Info.Level':'2'}}
    view=call('preview',**request)
    orig=profile.read_bytes();saved=secondfile.read_bytes()
    call('apply',digest=view['digest'],**request)
    assert profile.read_bytes()==orig and secondfile.read_bytes()!=saved
    call('undo',side=second,whole=False,who=second)
    assert profile.read_bytes()==orig and secondfile.read_bytes()==saved
    print('PASS two players, one unreadable profile, selected-player edit and independent recovery')
    data['characters']['pmc']['Inventory']['items'].append({'_id':'1'*24,'parentId':stash,'_tpl':tid,'location':{'x':0,'y':9,'r':0},'slotId':'hideout'})
    dump(secondfile,data)
    state=call('load',who=second);original=disk()
    try:call('preview',who=second,fp=state['fp'],cart=[dict(id=tid,qty=1)])
    except ValueError as exc:assert '空格' in str(exc)
    else:raise AssertionError('added items into full bottom rows')
    assert disk()==original
    print('PASS no available full rows, item grant refused without writes')
    system='59e7125688a45068a6249071'
    mail=dict(items=[dict(id=tid,qty=1200000)],text='离线补给 01',hours=72)
    request=dict(who=second,fp=state['fp'],mail=mail)
    view=call('preview',**request)
    assert view['mailed']==2 and view['stacks']==0 and disk()==original
    try:call('apply',digest=view['digest'],**dict(request,mail=dict(mail,text='变更')))
    except ValueError:pass
    else:raise AssertionError('mail body changed without preview')
    assert disk()==original
    call('apply',digest=view['digest'],**request)
    delivered=json.loads(secondfile.read_bytes())
    thread=delivered['dialogues'][system]
    assert thread['messages'][0]['text']==mail['text'] and thread['messages'][0]['maxStorageTime']==259200
    assert delivered['characters']==data['characters'] and profile.read_bytes()==orig
    checkpoint=disk()
    state=call('load',who=second)
    request=dict(who=second,fp=state['fp'],mail=dict(mail,text='补给 02'),remove=['1'*24])
    view=call('preview',**request)
    assert view['removed']==1 and view['mailed']==2
    call('apply',digest=view['digest'],**request)
    updated=json.loads(secondfile.read_bytes())
    assert len(updated['characters']['pmc']['Inventory']['items'])==1
    assert updated['dialogues'][system]['messages'][:-1]==thread['messages']
    assert updated['dialogues'][system]['new']==updated['dialogues'][system]['attachmentsNew']==2
    call('undo',who=second,side=second,whole=False)
    assert disk()==checkpoint
    call('undo',who=second,side=second,whole=False)
    assert disk()==original
    print('PASS mail in full stash, edited preview rejected, appended parcel with deletion and exact two-step restore')
    nested=json.loads(secondfile.read_bytes())
    inventory=nested['characters']['pmc']['Inventory']
    child='2'*24
    inventory['items'].append(dict(_id=child,_tpl=tid,parentId='1'*24,slotId='inner',location=dict(x=0,y=0,r=0)))
    inventory['favoriteItems']=[child]
    dump(secondfile,nested)
    templates=json.loads((db/'templates/items.json').read_bytes())
    templates[tid]['_props']['Grids']=[{'_name':'inner','_props':{'cellsH':2,'cellsV':2}}]
    dump(db/'templates/items.json',templates)
    state=call('load',who=second)
    assert len(state['stock'])==2 and all(row['reason'] for row in state['stock'])
    for which in ('1'*24,child):
        try:call('preview',who=second,fp=state['fp'],remove=[which])
        except ValueError:pass
        else:raise AssertionError('referenced nested deletion allowed')
    inventory['favoriteItems']=[]
    dump(secondfile,nested)
    state=call('load',who=second)
    try:call('preview',who=second,fp=state['fp'],remove=['1'*24,child])
    except ValueError:pass
    else:raise AssertionError('duplicate nested deletion allowed')
    for which,count in [('1'*24,2),(child,1)]:
        request=dict(who=second,fp=state['fp'],remove=[which])
        view=call('preview',**request)
        assert view['removed']==count
        call('apply',digest=view['digest'],**request)
        assert len(json.loads(secondfile.read_bytes())['characters']['pmc']['Inventory']['items'])==3-count
        call('undo',who=second,side=second,whole=False)
        assert json.loads(secondfile.read_bytes())==nested
    dump(secondfile,data)
    del templates[tid]['_props']['Grids']
    dump(db/'templates/items.json',templates)
    assert disk()==original
    print('PASS nested content removal, container deletion, protected references and overlaps')
    (db/'locales/global/ch.json').rename(db/'locales/global/en.json')
    assert len(call('load',who=second)['catalog'])==1
    verify_apps()
    print('PASS English localization fallback, multiple profiles and no free rows')
    before=disk()
    originalgame=game;game=parent/'新游戏目录 #2';game0=originalgame.rename(game)
    rt=game/'SPT_Runtime'
    assert subprocess.run([str(tool/'SPT-ModManager.exe'),'--check'],cwd=parent,timeout=10).returncode!=0
    dump(tool/'game.json',dict(build='5.0.0-48982',game=str(game),identity=pin))
    verify_apps()
    assert all((game/Path(k).relative_to(originalgame)).read_bytes()==v for k,v in before.items())
    print('PASS installed app suite accepts same-install relocation, no file changes')
    stub(game/'EscapeFromTarkov.exe','1.3.5.48983')
    for exe in ('SPT-ModManager.exe','应急停用.exe'):
        assert subprocess.run([str(tool/exe),'--check'],cwd=parent,timeout=12).returncode!=0
    print('PASS all production tools reject wrong game build')
