"""SPT 5.0.0 / 48982. Offline settings and character editor."""
import bisect, hashlib, itertools, json, math, os, re, secrets, sys, time, uuid
from pathlib import Path
from collections import defaultdict
HOME = Path(__file__).resolve().parent.parent
ROOT = None
DB = 'SPT_Data/database/'
CFG = 'SPT_Data/configs/'
PRO = 'user/profiles/'
G = DB+'globals.json'
MAPS = dict(bigmap='海关', woods='森林', factory4_day='工厂 · 日间', factory4_night='工厂 · 夜间',
    interchange='立交桥', shoreline='海岸线', rezervbase='储备站', lighthouse='灯塔', tarkovstreets='塔科夫街区',
    sandbox='中心区', sandbox_high='中心区 · 高等级', laboratory='实验室', labyrinth='迷宫', terminal='航站楼',
    factory_event='工厂 · 活动',laboratory_event='实验室 · 活动',laboratory_dark='实验室 · 暗夜',sandbox_start='中心区 · 新手')
CONFIGS = 'inraid insurance lostondeath location pmc bot health scavcase repair weather hideout quest trader ragfair inventory btrdelivery'.split()
def mp(m):return DB+'locations/'+m+'/base.json'
RULEFILE='user/mods/SPTWorkshop.Rules/settings.json'
ALLOW = {RULEFILE}|{CFG+n+'.json' for n in CONFIGS}|{mp(m)for m in MAPS}|{G}
def profile(name):return bool(re.fullmatch('[0-9a-fA-F]{24}[.]json',name))
def req(ok,msg):
    if not ok:raise ValueError(msg)
def guard(p):
    for q in (p,*p.parents):
        try:st=q.lstat()
        except FileNotFoundError:continue
        req(not (getattr(st,'st_file_attributes',0)&1024) and not q.is_symlink(),f'拒绝链接或联接路径 {q.name}')
def read(p):
    guard(p)
    return p.read_bytes()
def enc(obj):return json.dumps(obj,ensure_ascii=False,allow_nan=False,separators=(',',':'))
def sha(b):return hashlib.sha256(b).hexdigest()
def stamp():return time.strftime('%Y-%m-%d %H:%M:%S')
def js(raw):return json.loads(raw.decode('utf-8-sig'))
def put(p,raw,expected=None):
    guard(p)
    tmp=p.with_name('.spt-tuner-'+uuid.uuid4().hex+'.tmp')
    try:
        with tmp.open('xb') as f:
            f.write(raw); f.flush();os.fsync(f.fileno())
        if expected is not None:req(sha(read(p))==expected,'写入前检测到外部改动，已停止。请重新读盘。')
        os.replace(tmp,p)
    finally:tmp.unlink(missing_ok=True)
def store(p,o):put(p,enc(o).encode())
def movepath(rt,name):
    req(name in ALLOW or (name.startswith(PRO) and profile(name[len(PRO):])),'非授权配置路径')
    p=rt/name;guard(p)
    req(p.is_file() and p.stat().st_nlink==1,'文件缺失或存在硬链接，已停止。'+name)
    return p
def get(o,path):
    for part in path:o=o[part]
    return o
def display(x):
    if type(x)==bool:return '开启' if x else '关闭'
    return str(x)
def num(x,lo,hi,integer=True):
    try:v=float(x)
    except (ValueError,TypeError):raise ValueError('需要输入数字。')
    req(math.isfinite(v) and lo<=v<=hi,f'请输入 {lo} 到 {hi} 之间的数值。')
    req(not integer or v.is_integer(),'该项需要整数。')
    return int(v) if v.is_integer() else round(v,6)
# Walk only the modified branches. All other UTF-8 bytes, whitespace and JSON literals stay intact.
def make_patch(raw,edits):
    src=raw.decode('utf-8'); off=int(src.startswith('\ufeff'))
    dec=json.JSONDecoder()
    ws=re.compile(r'\s*').match
    changes=[]
    def visit(pos,ops):
        subs=defaultdict(dict)
        for path,new in ops.items():
            if not path:
                req(len(ops)==1,'字段重复')
                if isinstance(new,DropRows):
                    # Record contiguous removed ranges only, including the appropriate comma.
                    req(src[pos]=='[','待删除目标不是列表。')
                    spans=[];j=ws(src,pos+1).end()
                    while src[j]!=']':
                        stop=dec.raw_decode(src,j)[1];spans.append((j,stop));j=ws(src,stop).end()
                        if src[j]==',':j=ws(src,j+1).end()
                    req(new and min(new)>=0 and max(new)<len(spans) and len(new)<len(spans),'待删除行无效。')
                    i=0
                    while i<len(spans):
                        if i not in new:i+=1;continue
                        start=i
                        while i in new:i+=1
                        a,b=(spans[start][0],spans[i][0]) if i<len(spans) else (spans[start-1][1],spans[-1][1])
                        changes.append([a,src[a:b],''])
                    return j+1
                end=dec.raw_decode(src,pos)[1]
                changes.append([pos,src[pos:end],enc(new)])
                return end
            subs[path[0]][path[1:]]=new
        obj=src[pos]=='{'
        req(obj or src[pos]=='[','JSON 结构不匹配。')
        close='}' if obj else ']'
        j=ws(src,pos+1).end();idx=0
        while src[j]!=close:
            if obj:
                key,j=dec.raw_decode(src,j);j=ws(src,j).end()
                req(src[j]==':','键名异常');j=ws(src,j+1).end()
            else:key=idx
            if key in subs:j=visit(j,subs.pop(key))
            else:j=dec.raw_decode(src,j)[1]
            j=ws(src,j).end();idx+=1
            if src[j]==',':j=ws(src,j+1).end()
        if subs:
            extra=[]
            for k,values in subs.items():
                req(len(values)==1 and () in values and ((obj and isinstance(k,str)) or (not obj and k==idx+len(extra))),'字段路径缺失。')
                extra.append((enc(k)+':' if obj else '')+enc(values[()]))
            changes.append([j,'',(',' if idx else '')+','.join(extra)])
        return j+1
    visit(ws(src,off).end(),edits)
    delta=0
    for rec in changes:
        rec.append(rec[0]+delta);delta+=len(rec[2])-len(rec[1])
    return changes
def transform(data,patch,reverse=False):
    text=data.decode('utf-8');start=0;result=[]
    for a,b,c,d in patch:
        if reverse:a,b,c=d,c,b
        req(start<=a and text[a:a+len(b)]==b,'原值已改变，拒绝覆盖。')
        result.extend((text[start:a],c));start=a+len(b)
    result.append(text[start:])
    out=''.join(result).encode()
    js(out)
    return out

def check_limits(rt,old,new):
    grids={};limits={}
    db=js(read(rt/DB/'templates/items.json'))
    for tid,entries in old.get('grids',{}).items():
        for name,values in entries.items():
            base=next(g['_props'] for g in db[tid]['_props']['Grids'] if g['_name']==name)
            target=new.get('grids',{}).get(tid,{}).get(name,{})
            dims=[target.get(k,base[k[0].lower()+k[1:]]) for k in ('CellsH','CellsV')]
            if any(d<values.get(k,d) for k,d in zip(('CellsH','CellsV'),dims)):grids[tid,name]=dims
    for tid,values in old.get('items',{}).items():
        for key,field in [('StackMaxSize','StackObjectsCount'),('MaxDurability','Repairable'),('MaxHpResource','MedKit')]:
            if key not in values:continue
            n=new.get('items',{}).get(tid,{}).get(key,db[tid]['_props'][key])
            if n<values[key]:limits[tid,field]=n
    if not grids and not limits:return
    guard(rt/PRO)
    for path in (rt/PRO).glob('*.json'):
        if not profile(path.name):continue
        chars=js(read(path))['characters']
        for side in ('pmc','scav'):
            char=chars.get(side) or {}
            if 'Inventory' not in char:
                req(side!='pmc','无法核对仓库 '+path.name)
                continue
            rows=char['Inventory']['items']
            parents={r['_id']:r['_tpl'] for r in rows}
            children=defaultdict(list)
            for r in rows:children[r.get('parentId')].append(r)
            for r in rows:
                tid=r['_tpl'];u=r.get('upd') or {}
                msg=f"{path.name} {side} 物品 {r['_id']} 超出还原后限制，请先整理或拆分。"
                for k,v in [('StackObjectsCount',u.get('StackObjectsCount',1)),('Repairable',(u.get('Repairable') or {}).get('MaxDurability',0)),('MedKit',(u.get('MedKit') or {}).get('HpResource',0))]:
                    if (tid,k) in limits:req(v<=limits[tid,k],msg)
                dims=grids.get((parents.get(r.get('parentId')),r.get('slotId')))
                if not dims:continue
                loc=r['location'];props=db[tid]['_props']
                w,h=props['Width'],props['Height']
                todo=list(children[r['_id']]);seen=set()
                while todo:
                    child=todo.pop();uid=child['_id']
                    req(uid not in seen,msg);seen.add(uid)
                    if isinstance(child.get('location'),dict):continue
                    cp=db[child['_tpl']]['_props']
                    w+=sum(max(0,cp.get('ExtraSize'+d) or 0) for d in ('Left','Right'))
                    h+=sum(max(0,cp.get('ExtraSize'+d) or 0) for d in ('Up','Down'))
                    todo.extend(children[uid])
                if loc.get('r') in (1,'Vertical'):w,h=h,w
                req(0<=loc['x']<=dims[0]-w and 0<=loc['y']<=dims[1]-h,msg)

class History:
    def __init__(self,rt,home,idle):
        self.rt=rt;self.home=home;self.idle=idle
        self.tx=home/'history';self.state=home/'state.json';self.pending=home/'pending.json'
        for x in (home,self.tx,self.state,self.pending):guard(x)
    def index(self):return js(read(self.state)) if self.state.exists() else {}
    def load(self,ident):
        req(re.fullmatch('[a-f0-9]{32}',ident),'记录编号无效')
        return js(read(self.tx/(ident+'.json')))
    def original_tc(self,who,raw):
        # New entries store the prior balance. For v1.7.0, replay only verified
        # undo data in memory, never writing the reconstructed save to disk.
        profile=PRO+who
        try:
            stack=self.index().get(who,[])
            for i,ident in enumerate(stack):
                entry=self.load(ident)
                req(entry['id']==ident,'历史批次不匹配')
                plan=entry['files'][profile]
                if 'tcBefore' in plan:
                    value=plan['tcBefore']
                    return str(value) if type(value)==int and 0<=value<=2147483647 else None
                if 'TarCoin (TC)' in entry['titles'].get(who,[]):
                    for key in reversed(stack[i:]):
                        record=self.load(key)
                        req(record['id']==key,'历史批次不匹配')
                        raw=self.convert(raw,record['files'][profile],True)
                    value=js(raw)['characters']['pmc'].get('TarCoinBalance')
                    if value is None:return '0'
                    if type(value)==int and 0<=value<=2147483647:return str(value)
                    return None
        except (ValueError,KeyError,TypeError,OSError,AttributeError,IndexError):
            return None

    def report(self,who):
        out=[];self.damaged=0;self.database_files=set()
        for side,stack in self.index().items():
            if side not in ('rules',who):continue
            for ident in reversed(stack):
                try:
                    entry=self.load(ident)
                    files=[f for f in entry['files'] if self.side(f)==side]
                    req(files and entry['id']==ident and isinstance(entry['when'],str),'记录不完整')
                    self.database_files.update(f for f in files if f.startswith(DB))
                    out.append(dict(side='服务端' if side=='rules' else '角色',when=entry['when'],files=len(files),
                        info='、'.join(entry['titles'].get(side,[])[:6]),count=len(entry['titles'].get(side,[]))))
                except (ValueError,TypeError,KeyError,OSError,AttributeError):
                    self.damaged+=1
        return sorted(out,key=lambda x:x['when'],reverse=True)
    def side(self,name):return name[len(PRO):] if name.startswith(PRO) else 'rules'
    def plan(self,index,files,add=None):
        self.idle()
        req(not self.pending.exists(),'上次操作尚未完成，请先恢复。')
        before=self.index()
        req(bool(files) and index!=before,'没有需要修改的文件。')
        for name,plan in files.items():
            raw=read(movepath(self.rt,name))
            req(sha(raw)==plan['a'],'文件已在外部改变，请重新读取。'+name)
            proposed=self.convert(raw,plan,False)
            if name==RULEFILE:check_limits(self.rt,js(raw),js(proposed))
        self.tx.mkdir(exist_ok=True)
        for entry in add or []:store(self.tx/(entry['id']+'.json'),entry)
        job={'index':before,'next':index,'files':files}
        store(self.pending,job)
        try:
            for name,plan in files.items():
                self.idle()
                path=movepath(self.rt,name)
                out=self.convert(read(path),plan,False)
                put(path,out,plan['a'])
                req(sha(read(path))==plan['b'],'写入后校验失败。')
            for name,plan in files.items():
                req(sha(read(movepath(self.rt,name)))==plan['b'],'提交前文件已在外部变化。')
            req(self.index()==before,'历史索引已变化。')
            store(self.state,index)
        except Exception as ex:
            try:self.recover()
            except Exception as e:raise ValueError('操作尚未完成，请到还原页恢复。'+str(e)) from ex
            raise ValueError('操作已回退。'+str(ex)) from ex
        self.pending.unlink()
    def convert(self,raw,plan,back):
        a,b=('b','a') if back else ('a','b')
        req(sha(raw)==plan[a],'文件与还原记录不一致，拒绝覆盖。')
        for patch in (reversed(plan['steps']) if back else plan['steps']):
            raw=transform(raw,patch,plan['undo']!=back)
        req(sha(raw)==plan[b],'还原校验失败。')
        return raw
    def recover(self):
        self.idle();pending=js(read(self.pending))
        if self.index()==pending['next']:
            for name,plan in pending['files'].items():
                req(sha(read(movepath(self.rt,name)))==plan['b'],'已提交文件发生改变，请检查。')
        else:
            req(self.index()==pending['index'],'还原记录异常。')
            restores=[]
            for name,plan in reversed(list(pending['files'].items())):
                path=movepath(self.rt,name);raw=read(path)
                if sha(raw)==plan['a']:continue
                req(sha(raw)==plan['b'],'文件已被其他程序改动，暂停回退。请先核对 '+name)
                restores.append((name,self.convert(raw,plan,True),plan))
            for name,data,plan in restores:
                self.idle()
                path=movepath(self.rt,name)
                put(path,data,plan['b'])
                req(sha(read(path))==plan['a'],'回退后校验失败。'+name)
        self.pending.unlink()
    def commit(self,plans,titles):
        req(not any(f.startswith(DB) for f in plans),'SPT 数据库受启动校验保护，禁止直接修改。')
        index=self.index();ident=uuid.uuid4().hex
        for side in {self.side(f) for f in plans}:index.setdefault(side,[]).append(ident)
        self.plan(index,plans,[dict(id=ident,files=plans,when=stamp(),titles=titles)])
    def restore_database(self):
        # Split mixed batches without changing the original records. The profile
        # stack can still refer to them. Only swap the index after all checks pass.
        index=self.index()
        keep=[];copies=[];plans={}
        for ident in reversed(index.get('rules',[])):
            entry=self.load(ident)
            req(entry['id']==ident,'历史记录编号不匹配。')
            rules={f:r for f,r in entry['files'].items() if self.side(f)=='rules'}
            selected={f:r for f,r in rules.items() if f.startswith(DB)}
            if not selected:
                keep.append(ident)
                continue
            for name,rec in selected.items():
                self.append_undo(plans,name,rec)
            rest={f:r for f,r in rules.items() if f not in selected}
            if rest:
                new_id=uuid.uuid4().hex
                titles=['保留配置 · '+Path(f).name for f in rest]
                copies.append(dict(id=new_id,when=entry['when'],files=rest,titles={'rules':titles}))
                keep.append(new_id)
        req(plans,'没有可还原的数据库记录。请保留原工坊的 Tuner/history 和 state.json，或从同版本原包恢复报错文件。')
        index['rules']=list(reversed(keep))
        for name,plan in plans.items():
            current=sha(read(movepath(self.rt,name)))
            req(current==plan['a'],name+' 与修改记录不符，未覆盖。请从同版本原包核对并恢复该文件。')
        self.plan(index,plans,copies)

    @staticmethod
    def append_undo(plans,name,rec):
        plan=plans.setdefault(name,dict(a=rec['b'],b=rec['b'],steps=[],undo=True))
        req(plan['b']==rec['b'],'记录间检测到外部改动，请逐次撤销。')
        plan['b']=rec['a'];plan['steps'].extend(reversed(rec['steps']))

    def undo(self,side,whole=False):
        index=self.index();stack=index.get(side,[])
        req(stack,'该分区没有可撤销的记录。')
        plans={}
        for _ in range(len(stack) if whole else 1):
            ident=stack.pop()
            try:
                old=self.load(ident)
                req(old['id']==ident and any(self.side(k)==side for k in old['files']),'批次与目标不匹配')
            except (ValueError,OSError,TypeError,KeyError):
                raise ValueError('此批次的还原文件缺失或异常，未写入。请检查 Tuner/history/'+ident+'.json。')
            for name,rec in old['files'].items():
                if self.side(name)!=side:continue
                self.append_undo(plans,name,rec)
        for name,plan in plans.items():
            req(sha(read(movepath(self.rt,name)))==plan['a'],
                '该文件在应用后有新改动，已保护当前进度。'+('请使用模组管理器的存档备份选择还原点。' if side!='rules' else name))
        self.plan(index,plans)


SK=dict(zip('Endurance Strength Vitality Health StressResistance Metabolism Immunity Perception Intellect Attention Charisma Pistol Revolver SMG Assault Shotgun Sniper LMG HMG Launcher AttachedLauncher Throwing Melee DMR AimDrills TroubleShooting Surgery CovertMovement Search MagDrills LightVests HeavyVests WeaponTreatment Crafting HideoutManagement'.split(),
    '耐力 力量 活力 健康 压力抵抗 新陈代谢 免疫力 感知 智力 专注 魅力 手枪 左轮手枪 冲锋枪 突击步枪 霰弹枪 栓动步枪 轻机枪 重机枪 发射器 下挂榴弹 投掷 近战 精确射手步枪 瞄准训练 故障排除 外科手术 潜行 搜索 弹匣训练 轻甲 重甲 武器保养 制作 藏身处管理'.split()))
SK.update(Auctions='拍卖',Cleanoperations='清洁行动',FieldMedicine='战地医疗',FirstAid='急救',
          NightOps='夜间行动',Shadowconnections='隐秘关系',Taskperformance='任务执行')
def whole(x):return type(x) is int and 0<=x<=2147483647
BODY=dict(Head='头部',Chest='胸部',Stomach='腹部',LeftArm='左臂',RightArm='右臂',LeftLeg='左腿',RightLeg='右腿')
TYPES=dict(Money='货币',KeyMechanical='钥匙',Keycard='门卡',Ammo='弹药',MedKit='急救包',Medical='医疗',MedicalSupplies='医疗物资',Drugs='药物',
    Stimulator='针剂',Drink='饮品',Food='食物',Electronics='电子产品',Battery='电池',BuildingMaterial='建材',HouseholdGoods='日用品',Jewelry='贵重品',
    Lubricant='润滑剂',Tool='工具',Info='情报',Other='杂物',BarterItem='交易物资',HeadSet='耳机',Hat='帽子',Mask='面罩',SimpleContainer='储物箱',
    MobContainer='便携容器',Flashlight='手电筒',Scope='瞄准镜',Magazine='弹匣',Silencer='消音器',ThrowWeap='投掷物')
TC_KEY='p/characters.pmc.TarCoinBalance'
CURRENCY={'5449016a4bdc2d6f028b456f':'卢布','5696686a4bdc2da3298b456a':'美元',
          '569668774bdc2da2298b4568':'欧元','5d235b4d86f7742e017bc88a':'GP 币'}
TYPES.update(AmmoBox='盒装弹药',Armor='防弹衣',PlateCarrier='防弹胸挂',Helmet='头盔',Plates='插板',ChestRig='胸挂',Backpack='背包',
    AssaultCarbine='卡宾枪',AssaultRifle='突击步枪',Pistol='手枪',Smg='冲锋枪',Shotgun='霰弹枪',MarksmanRifle='精确射手步枪',
    SniperRifle='狙击步枪',SAW='机枪',LMG='机枪',RevolverPistol='左轮手枪',RevolverShotgun='霰弹枪',RocketLauncher='发射器',
    GrenadeLauncher='信号弹与发射器',Launcher='下挂发射器',RevolverLauncher='发射器',Rocket='弹药',RepairKits='维修套件',Fuel='燃料',
    ArmBand='臂章',Visors='眼镜',HelmetArmor='头盔配件',HelmetCover='头盔配件',HelmetHeadSet='头盔配件',BallisticMask='防弹面罩',
    FaceShields='面罩',GasMask='防毒面具',AuxiliaryMod='辅助配件',Barrel='枪管',Bipod='脚架',Charge='拉机柄',FlashHider='消焰器',
    Foregrip='前握把',Gasblock='导气箍',Handguard='护木',IronSight='机械瞄具',Mount='基座',MuzzleCombo='枪口装置',PistolGrip='握把',
    Receiver='机匣',Stock='枪托',Collimator='反射瞄具',CompactCollimator='反射瞄具',AssaultScope='瞄准镜',OpticScope='瞄准镜',SpecialScope='瞄准镜',
    NightVision='夜视仪',ThermalVision='热成像',TacticalCombo='战术设备',CylinderMagazine='弹匣',OneHandedLongMelee='近战武器',
    OneHandedShortMelee='近战武器',TwoHandedMelee='近战武器',Tarko='收藏玩偶',PromoContainer='活动补给箱',EventContainer='活动物资',
    RewardContainer='奖励箱',ArenaContainer='竞技场物资',SpecItem='特殊物品',Map='地图',Notes='笔记',Flyer='传单',Tapes='磁带',
    Compass='指南针',VolumetricThrowWeapon='投掷物',Multitools='工具',PortableRangeFinder='测距仪',SecretExit='秘密撤离',
    BattlePassDocument='通行证',RadioTransmitter='无线电',CultistAmulet='护身符',MarkOfUnknown='特殊物品',PlantingKits='工具',Recorder='记录仪',
    SpringDrivenCylinder='弹匣')
SYSTEM='59e7125688a45068a6249071'
BAG=('characters','pmc','Inventory','items')
class DropRows(set):pass
def fresh(ids):
    while True:
        uid=secrets.token_hex(12)
        if uid not in ids:ids.add(uid);return uid
def icon_info(book):
    icons={}
    for cat in book.get('Categories',[]):
        match=re.fullmatch('/files/handbook/([0-9a-f]{24}[.]png)',cat.get('Icon')or '')
        if match:icons[cat['Id']]=match[1]
    return {x['Id']:icons.get(x.get('ParentId'), '')for x in book['Items']}
AREA_NAMES = ('通风系统 安全门 卫生间 仓库 发电机 供暖系统 集水器 医疗站 营养站 休息区 工作台 情报中心 '
              '射击场 图书馆 Scav宝箱 照明系统 荣誉墙 空气过滤单元 太阳能 酿酒器 比特币矿场 '
              '圣诞树 破损的墙 健身房 武器架 武器架副面 装备架 邪教圈').split()

QUEST_LABELS='锁定 可接取 进行中 可交付 已完成 失败 失败后可重试 已标记失败 已过期 等待解锁'.split()
QUEST_CODES='Locked AvailableForStart Started AvailableForFinish Success Fail FailRestartable MarkedAsFailed Expired AvailableAfter'.split()
REWARD_LABEL=dict(Experience='经验',TraderStanding='商人好感',Item='物品',Skill='技能',TraderUnlock='解锁商人',
    AssortmentUnlock='商店解锁',NotificationPopup='通知',ProductionScheme='制作配方',Achievement='成就',Pockets='口袋')
def quest_state(v):
    if v in QUEST_CODES:return QUEST_CODES.index(v)
    return int(v) if str(v) in '0 1 2 3 4 5 6 7 8 9'.split() else -1
def completed_before(q):
    timers=q.get('statusTimers') or {}
    return quest_state(q.get('status'))==4 or not isinstance(timers,dict) or '4' in timers or 'Success' in timers

class Studio:
    def __init__(self,rt,who=''):
        self.rt=rt
        self.fields={};self.links={};self.raw={};self.docs={};self.pairs=[];self.titles=defaultdict(list)
        self.presets=defaultdict(dict)
        self.users={};self.choices=[];self.stash='';self.notices=[];self.catalog_hash=''
        self.load_users()
        if who:req(who in self.users,'角色不可用，请重读。')
        self.who=who or next(iter(self.users),'')
        self.profile=PRO+self.who if self.who else ''
        self.globals=self.doc(G)['config']
        self.levels=list(itertools.accumulate(x['exp']for x in self.globals['exp']['level']['exp_table']))
        self.traders={x['traderId']:x['_name'].capitalize() for x in self.doc(CFG+'trader.json')['updateTime']}
        self.rules()
        if (self.rt/CFG/"location.json").is_file():self.wave_fields()
        self.items={};self.stacks={};self.stockRows=[];self.removable={}
        if self.who:
            self.pmc=self.doc(self.profile)['characters']['pmc']
            try:
                self.player()
                self.inventory()
                self.hideout()
            except (KeyError,IndexError,TypeError,AttributeError,ValueError,OSError) as exc:
                self.fields={key:v for key,v in self.fields.items() if not key.startswith('p/')}
                self.presets.pop('恢复状态',None)
                self.indexed=False
                self.stacks={};self.catalog=[];self.goods={};self.stockRows=[];self.removable={}
                self.notices.append('此角色结构异常，已关闭角色编辑。可切换角色或在模组管理器还原存档。'+str(exc)[:84])
        if not getattr(self,'indexed',False):
            for title in list(self.presets):
                if any(k not in self.fields for k in self.presets[title]):del self.presets[title]
        if self.who:
            path=DB+'templates/quests.json'
            try:self.raw[path]=read(self.rt/path)
            except (ValueError,OSError):pass
        if self.who and self.pmc.get('Hideout'):
            path=DB+'hideout/customAreas.json'
            try:self.raw[path]=read(self.rt/path)
            except (ValueError,OSError):pass
        if getattr(self,'indexed',False):
            try:self.progression()
            except (TypeError,ValueError,AttributeError,KeyError,IndexError):
                self.progressNotes.append('部分角色字段无法核对，请检查存档和模板。')
        if getattr(self,'indexed',False):
            try:self.runtime_fields()
            except (ValueError,OSError,AttributeError,KeyError,TypeError):
                self.fields={k:f for k,f in self.fields.items() if f['page'] not in ('空间扩展','物品模板')}
                self.notices.append('扩展配置无法读取，已停用模板编辑。')
        self.fp=sha(enc([self.catalog_hash,{k:sha(v)for k,v in sorted(self.raw.items())}]).encode())
    def load_users(self):
        guard(self.rt/PRO)
        for file in sorted((self.rt/PRO).glob('*.json')):
            if not profile(file.name):continue
            try:
                person=js(read(file))['characters']['pmc'];info=person['Info']
                req(isinstance(person['Inventory']['items'],list) and 'Health' in person and 'Skills' in person,'角色尚未初始化')
                self.users[file.name]=str(info['Nickname'])+'   ·   Lv.'+str(info['Level'])+'   ·   '+file.stem[-6:]
            except Exception:
                self.notices.append('已跳过无法读取或尚未初始化的角色 '+file.stem[-6:]+'。')
    def doc(self,f):
        if f not in self.docs:
            self.raw[f]=read(movepath(self.rt,f));self.docs[f]=js(self.raw[f])
        return self.docs[f]
    def add(self,page,group,title,f,parts,lo=0,hi=100,typ='int',note='',options=None,virtual=None,tag=''):
        if isinstance(parts,str):parts=tuple(int(k) if k.isdigit() else k for k in parts.split('.'))
        if f=='p':f=self.profile;parts=('characters','pmc')+parts
        elif '/' not in f:f=CFG+f+'.json'
        if f.startswith(DB):return None
        try:val=get(self.doc(f),parts) if virtual is None else virtual
        except (KeyError,IndexError,TypeError):return None
        if isinstance(val,bool):typ='bool'
        if typ=='enum' and str(val) not in options:options=[str(val),*options]
        if not isinstance(val,(str,bool,int,float)):return None
        if not isinstance(val,bool) and typ not in ('enum','bool','text') and (not isinstance(val,(int,float)) or val<lo or val>hi):return None
        key=('p' if f==self.profile else f.split('/')[-2] if 'locations/' in f else Path(f).stem)+'/'+'.'.join(map(str,parts))
        req(key not in self.fields,'字段重复 '+key)
        self.links[key]=(f,parts)
        self.fields[key]=dict(id=key,page=page,group=group,title=title,kind=typ,min=lo,max=hi,value=display(val),
            note=note,options=options or [],tag=tag,source=f.split('/')[-1]+'  ·  '+'.'.join(map(str,parts)))
        return key
    def quick(self,name,key,value):
        if key:self.presets[name][key]=display(value)
    def rules(self):
        a=self.add;q=self.quick
        def many(page,group,f,spec):
            for row in spec.split('|'):
                bits=row.split()
                args=bits[2:];lo=float(args[0]) if args else 0;hi=float(args[1]) if len(args)>1 else 100
                typ='float' if 'f' in args else 'int'
                yield a(page,group,bits[1],f,bits[0],lo,hi,typ)
        def block(*args):return list(many(*args))
        raid='战局规则';ai='AI 与首领';dl='死亡与保险';eco='交易与市场';work='藏身处任务';cl='时间与天气';loot='地图与物资'
        for k,v in {'bossEnabled':'启用首领','scavWars':'Scav 内战','taggedAndCursed':'全场追杀玩家','randomWeather':'随机天气','randomTime':'随机时间'}.items():
            key=a(raid,'开局选项',v,'inraid','raidMenuSettings.'+k)
            if k=='bossEnabled':q('首领挑战',key,True);q('新手练习',key,False)
        for k,vals in [('aiDifficulty',['AsOnline','Easy','Normal','Hard','Impossible','Random']),('aiAmount',['AsOnline','None','Low','Medium','High','Horde'])]:
            key=a(raid,'开局选项','AI 难度' if k=='aiDifficulty' else 'AI 数量','inraid','raidMenuSettings.'+k,typ='enum',options=vals,note='AsOnline 沿用默认设置')
            q('新手练习',key,'Easy' if k=='aiDifficulty' else 'Low')
        for key in block(raid,'带出与任务标记','inraid','keepFiRSecureContainerOnDeath 死亡后安全箱保留搜刮标记|alwaysKeepFoundInRaidOnRaidEnd 结算保留战局内发现标记'):
            q('轻松搜刮',key,True)
        block(raid,'撤离声望','inraid','carExtractBaseStandingGain 载具撤离 0 5 f|coopExtractBaseStandingGain 合作撤离 0 5 f|scavExtractStandingGain Scav撤离 0 5 f')
        block(loot,'弹匣与容器','location','minFillLooseMagazinePercent 散落弹匣最低填充率%|minFillStaticMagazinePercent 容器弹匣最低填充率%|magazineLootHasAmmoChancePercent 散落弹匣有弹概率%|staticMagazineLootHasAmmoChancePercent 容器弹匣有弹概率%|allowDuplicateItemsInStaticContainers 容器允许重复物品')
        for m,label in [('default','默认'),*MAPS.items()]:
            a(ai,'按地图限制 AI 数量',label,'bot',('maxBotCap',m),0,150,tag='地图 AI 上限',
              note='bot.json · 服务端地图上限，与原全局上限不同')
        block(ai,'PMC 生成','pmc','isUsec USEC占比%|looseWeaponInBackpackChancePercent 背包额外武器概率%|weaponHasEnhancementChancePercent 武器强化概率%|forceHealingItemsIntoSecure 医疗物品放入安全箱|useDifficultyOverride 覆盖PMC难度')
        a(ai,'PMC 生成','指定难度','pmc','difficulty',typ='enum',options=['AsOnline','Easy','Normal','Hard','Impossible'],note='需要同时开启「覆盖PMC难度」')
        for k,t in zip(['easy','normal','hard','impossible'],['简单','普通','困难','极难']):
            self.pairs.append([a(ai,'PMC 等级分布',t+label,'pmc',f'levelRangeByDifficulty.{k}.{x}',1,79) for x,label in [('min','下限'),('max','上限')]])
        block(ai,'游荡三人组','bot','goonSpawnSystem.enabled 启用轮换系统|goonSpawnSystem.spawnChance 刷新概率%|goonSpawnSystem.rotationIntervalHours 轮换间隔（小时） 1 168')
        for m,mn in MAPS.items():
            if not (self.rt/mp(m)).is_file():continue
            for name,title in [('looseLootMultiplier','散落战利品倍率'),('staticLootMultiplier','容器战利品倍率')]:
                key=a(loot,mn,title,'location',name+'.'+m,0,12,'float',tag='物资倍率')
                q('轻松搜刮',key,2)
        for k,n in zip('Headwear Earpiece FaceCover ArmorVest Eyewear TacticalVest PocketItems Backpack Holster FirstPrimaryWeapon SecondPrimaryWeapon Scabbard ArmBand Compass SecuredContainer'.split(),
            '头部装备 耳机 面罩 防弹衣 眼镜 弹挂 口袋物品 背包 手枪 主武器 副武器 近战武器 袖标 指南针 安全箱'.split()):
            key=a(dl,'死亡时丢失 · 关闭即保留','丢失'+n,'lostondeath','equipment.'+k,tag='丢失开关')
            q('保留装备',key,False)
        for k,n in [('questItems','任务物品'),('specialSlotItems','特殊槽物品')]:
            q('保留装备',a(dl,'死亡时丢失 · 关闭即保留','丢失'+n,'lostondeath',k,tag='丢失开关'),False)
        for tid in self.doc(CFG+'insurance.json')['returnChancePercent']:
            q('省心保险',a(dl,'保险返还概率',self.traders.get(tid,tid)+' %','insurance',('returnChancePercent',tid)),100)
        ks=block(dl,'保险理赔','insurance','returnTimeOverrideSeconds 返还时间（秒，0默认） 0 604800|storageTimeOverrideSeconds 保管时间（秒，0默认） 0 2592000|simulateItemsBeingTaken 模拟装备被搜走|chanceNoAttachmentsTakenPercent 配件全部保留概率%|minAttachmentRoublePriceToBeTaken 可被拆走配件最低价 0 10000000')
        for k,v in zip(ks,[120,604800,False,100]):q('省心保险',k,v)
        block(dl,'伤后恢复','health','healthMultipliers.blacked 部位损毁系数 0 1 f|healthMultipliers.death 死亡生命系数 0 1 f|save.health 保存健康状态')
        block(dl,'BTR 运输','btrdelivery','returnTimeOverrideSeconds 送达时间（秒，0默认） 0 604800')
        block(eco,'成交与费用','ragfair','sell.fees 收取费用|sell.chance.base 基础成交率%|sell.chance.sellMultiplier 成交倍率 0.01 20 f|dynamic.purchasesAreFoundInRaid 市场购买带搜刮标记')
        block(eco,'商人库存','trader','traderPriceMultiplier 商人价格倍率 0.01 25 f|purchasesAreFoundInRaid 商人购买带搜刮标记|updateTimeDefault 默认补货间隔（秒） 60 86400')
        for i,t in enumerate(self.doc(CFG+'trader.json')['updateTime']):
            self.pairs.append([a(eco,'商人补货间隔 · 秒',t['_name'].capitalize()+' '+title,'trader',('updateTime',i,'seconds',part),30,604800) for part,title in [('min','最短'),('max','最长')]])
        block(eco,'修理','repair','priceMultiplier 维修费用倍率 0 100 f|applyRandomizeDurabilityLoss 随机耐久损失|armorKitSkillPointGainPerRepairPointMultiplier 护甲修理技能倍率 0 20 f')
        flea='跳蚤市场'
        for path,label,lo,hi,kind in [
                ('dynamic.offerItemCount.default','默认报价数量',0,500,'int'),
                ('dynamic.endTimeSeconds','报价时长（秒）',1,604800,'int'),
                ('dynamic.priceRanges.default','普通价格倍率',0.01,100,'float'),
                ('dynamic.priceRanges.pack','整包价格倍率',0.01,100,'float'),
                ('dynamic.priceRanges.preset','预设价格倍率',0.01,100,'float'),
                ('dynamic.rating','生成卖家信誉',-1000,100000,'float'),
                ('sell.time','成交等待',0,86400,'float')]:
            self.pairs.append([a(flea,'报价区间',label+n,'ragfair',path+'.'+k,lo,hi,kind)
                               for k,n in [('min','下限'),('max','上限')]])
        limits=[a(flea,'成交','成交率'+label+' %','ragfair','sell.chance.'+name+'SellChancePercent')
                for name,label in [('min','下限'),('max','上限')]]
        self.pairs.append(limits)
        for key in limits:q('快速成交',key,100)
        block(flea,'市场规则','ragfair','tieredFlea.enabled 按品类限制等级|dynamic.blacklist.enableBsgList 原版禁售清单|dynamic.blacklist.enableQuestList 禁售任务物品|dynamic.blacklist.traderItems 排除商人物品|dynamic.removeSeasonalItemsWhenNotInEvent 移除过期活动物品|offerListingTaxMultiplier 上架税倍率 0 100 f|dynamic.barter.chancePercent 以物易物概率%|dynamic.pack.chancePercent 整包报价概率% 0 100 f')
        for key in self.fields:
            if key=='ragfair/sell.chance.base':q('快速成交',key,100)
            if key=='repair/priceMultiplier':q('免费维修',key,0)
            if key=='repair/applyRandomizeDurabilityLoss':q('免费维修',key,False)
            if key.startswith('insurance/') and key in self.presets['省心保险']:
                q('完整快速回保',key,60 if key.endswith('/returnTimeOverrideSeconds') else self.presets['省心保险'][key])
        for cid,entry in self.doc(CFG+'ragfair.json').get('dynamic',{}).get('condition',{}).items():
            if not isinstance(entry,dict):continue
            for mode in ['current','max']:
                pair=[a(flea,'商品成色',str(entry.get('_name',cid))+(' 当前' if mode=='current' else ' 上限')+label,
                        'ragfair',('dynamic','condition',cid,mode,k),0,1,'float') for k,label in [('min','下限'),('max','上限')]]
                self.pairs.append(pair)
                for key in pair:q('满耐久报价',key,1)
        ks=block(work,'建造与制作','hideout','overrideCraftTimeSeconds 制作秒数（-1默认） -1 604800|overrideBuildTimeSeconds 建造秒数（-1默认） -1 604800|craftingExpAmount 制作经验 0 1000 f|craftingExpForHoursOfCrafting 持续制作经验 0 1000 f')
        for k in ks[:2]:q('极速建造',k,30)
        block(work,'邪教圈','hideout','cultistCircle.maxRewardItemCount 奖励数量上限 1 30|cultistCircle.highValueThresholdRub 高价值阈值 1 99999999|cultistCircle.hideoutTaskRewardTimeSeconds 任务奖励秒数 1 604800')
        block(work,'Scav 宝箱','scavcase','allowBossItemsAsRewards 允许首领物品|allowMultipleAmmoRewardsPerRarity 允许多组弹药|allowMultipleMoneyRewardsPerRarity 允许多组货币')
        for i,t in enumerate(self.doc(CFG+'quest.json')['repeatableQuests']):
            n={'Daily':'每日任务','Weekly':'每周任务','Daily_Savage':'Scav 日常'}.get(t['name'],t['name'])
            for k,label,lo,hi in [('resetTime','刷新间隔（秒）',600,2592000),('numQuests','任务数量',1,15),('minPlayerLevel','最低等级',1,79)]:
                a(work,n,label,'quest',('repeatableQuests',i,k),lo,hi)
        q('慢速探索',a(cl,'时间流速','游戏时间倍率','weather','acceleration',1,60),2)
        block(cl,'天气变化','weather','weather.keepWeatherChance 延续天气概率%|weather.cloudChangeRate 云层变化率 0 10 f|weather.temperature.variation 温度浮动 0 35')
        for season,name in [('default','常规天气权重'),('WINTER','冬季天气权重')]:
            for weather,label in [('SUNNY','晴天'),('CLOUDY','阴天'),('RAINY','雨天')]:
                q('晴日出击',a(cl,name,label,'weather','weather.weatherPresetWeight.'+season+'.'+weather,0,1000),100 if weather=='SUNNY' else 0)
        for i in range(24):a(cl,'每小时温度',f'{i:02d} 时 · 温度 °C','weather',('weather','temperature','byInRaidHour',i),-50,55)


    def wave_fields(self):
        page='波次与首领'
        location=self.doc(CFG+'location.json')
        self.waveLinks={}
        waves=location.get('customWaves') or {}
        pmc=self.doc(CFG+'pmc.json')
        self.add(page,'全局开关','加载附加波次','location','addCustomBotWavesToMaps',note='同时影响已有附加波次')
        self.add(page,'全局开关','替换原生 PMC 波次','pmc','removeExistingPmcWaves',note='影响全部地图，修改前核对各地图 PMC 数量')
        for m,label in MAPS.items():
            if not (self.rt/mp(m)).is_file():continue
            try:base=self.doc(mp(m))
            except (ValueError,OSError):continue
            if not isinstance(base,dict):continue
            limit=base.get('EscapeTimeLimitPVE') or base.get('EscapeTimeLimit') or 40
            if not isinstance(limit,(float,int)) or not 1<=limit<=600:continue
            maxTime=int(limit*60)-1
            for i,w in enumerate((pmc.get('customPmcWaves') or {}).get(m) or []):
                if not isinstance(w,dict) or w.get('BossName') not in ('pmcBEAR','pmcUSEC'):continue
                title=f"PMC {i+1} · "+w['BossName'][3:]
                def wave(k,n,*args,**kw):
                    return self.add(page,label,title+' · '+n,'pmc',('customPmcWaves',m,i,k),*args,**kw)
                wave('BossChance','概率 %',0,100,'float',tag='PMC 概率')
                wave('Time','出现秒数',-1,maxTime,'float')
                wave('IgnoreMaxBots','忽略上限')
                for k,n in [('BossDifficult','队长难度'),('BossEscortDifficult','随从难度')]:
                    wave(k,n,typ='enum',options=['easy','normal','hard','impossible'])
                wave('BossEscortAmount','随从数',typ='enum',options=[str(x) for x in range(10)],note='原值含逗号表示随机抽取')
            if not all(isinstance(waves.get(k),dict) and isinstance(waves[k].get(m,[]),list) for k in ('normal','boss')):continue
            def field(kind,k,title,default,lo=0,hi=100,options=None):
                key=self.add(page,label,title,'location',('customWaves',kind,m,'plan',k),lo,hi,
                    'enum' if options else 'int',virtual=default,options=options,note='仅追加，保留原波次')
                self.waveLinks[key]=(kind,m,k,base,maxTime)
            if any(w.get('WildSpawnType')=='assault' for w in base.get('waves') or []):
                field('normal','count','追加 Scav 波数',0,0,20)
                field('normal','size','每波人数',2,1,15)
                field('normal','start','首波秒数',30,0,maxTime)
                field('normal','step','间隔秒数',120,15,3600)
                field('normal','level','Scav 难度','normal',options=['easy','normal','hard','impossible'])
            names=sorted({w['BossName'] for w in base.get('BossLocationSpawn') or [] if str(w.get('BossName','')).startswith('boss')
                and not w.get('TriggerId') and not w.get('TriggerName') and 'pve' in (w.get('SpawnMode') or ['pve'])})
            if names:
                field('boss','name','追加本地图首领','不追加',options=['不追加',*names])
                field('boss','chance','附加首领概率 %',50,1,100)
                field('boss','start','附加首领秒数',-1,-1,maxTime)
    def plan_waves(self,parsed,edits,changes):
        groups=defaultdict(dict)
        for key,link in getattr(self,'waveLinks',{}).items():
            if key in parsed:groups[link[:2]]['link']=link
        for key,(kind,m,k,base,end) in getattr(self,'waveLinks',{}).items():
            if (kind,m) in groups:
                f=self.fields[key]
                groups[kind,m][k]=parsed.get(key,f['value'] if f['kind']=='enum' else int(f['value']))
        for (kind,m),v in groups.items():
            base,end=v['link'][3:]
            file=CFG+'location.json';loc=self.doc(file)
            req(parsed.get('location/addCustomBotWavesToMaps',loc.get('addCustomBotWavesToMaps')) is True,'追加前请开启加载附加波次。')
            original=loc['customWaves'][kind].get(m,[])
            new=[]
            if kind=='normal':
                req(v['count']>0,'请设置追加 Scav 波数。')
                req(v['start']+(v['count']-1)*v['step']<=end,'最后一波超出战局时长。')
                samples=[w for w in base['waves'] if w.get('WildSpawnType')=='assault']
                seq=max([w.get('number',0) for w in base['waves']+original]+[0])+1
                for j in range(v['count']):
                    sec=v['start']+v['step']*j
                    new.append(dict(samples[j%len(samples)],number=seq+j,time_min=sec,time_max=sec,
                        slots_min=v['size'],slots_max=v['size'],BotPreset=v['level'],SpawnMode=['pve']))
                detail=f"{v['count']} 波 × {v['size']} 人 · {v['start']} 秒起每 {v['step']} 秒 · {v['level']}"
            else:
                req(v['name']!='不追加','请选择追加的首领。')
                w=next(x for x in base['BossLocationSpawn'] if x['BossName']==v['name'] and not x.get('TriggerId')
                       and not x.get('TriggerName') and 'pve' in (x.get('SpawnMode') or ['pve']))
                new=[dict(w,BossChance=v['chance'],Time=v['start'],SpawnMode=['pve'],RandomTimeSpawn=False)]
                detail=f"{v['name']} · {v['chance']}% · {v['start']} 秒"
            req(not any(all(x.get(k)==w.get(k) for k in w if k!='number') for x in original for w in new),'已有相同附加波次，已阻止重复。')
            edits[file]['customWaves',kind,m]=original+new
            title=MAPS[m]+' · 追加 '+('Scav' if kind=='normal' else '首领')
            self.titles['rules'].append(title)
            changes.append(dict(name=title+' · '+detail,old=str(len(original))+' 波',new=str(len(original+new))+' 波',file='location.json'))
    def player(self):
        a=self.add;p=self.pmc
        a('角色属性','等级与进度','PMC 等级','p','Info.Level',1,len(self.levels),note='修改时同步到该等级的起始经验')
        a('角色属性','等级与进度','累计经验','p','Info.Experience',0,self.levels[-1],note='修改时自动换算等级，等级与经验二选一')
        a('角色属性','等级与进度','重置 Scav 等待','p','Info.SavageLockTime',typ='bool',virtual=False,note='将当前冷却截止时间归零')
        for key,n in [('Energy','能量'),('Hydration','水分')]:
            cap=p['Health'][key]['Maximum']
            self.quick('恢复状态',a('角色属性','当前状态',n,'p','Health.'+key+'.Current',0,cap,'float'),cap)
        for key,n in BODY.items():
            cap=p['Health']['BodyParts'][key]['Health']['Maximum']
            self.quick('恢复状态',a('角色属性','当前状态',n+' · 生命值','p','Health.BodyParts.'+key+'.Health.Current',0,cap,'float'),cap)
        for i,x in enumerate(p['Skills']['Common']):
            name=x['Id']
            if name not in SK:continue
            a('技能专精','常用技能  ·  100 点为一级',SK[name],'p',('Skills','Common',i,'Progress'),0,5100,'float',note=name+' · Lv.'+str(int(x['Progress']//100)) if type(x.get('Progress')) in (float,int) else name,tag='技能点数')
        for i,x in enumerate(p['Skills'].get('Mastering',[])):
            if isinstance(x,dict) and 'Progress' in x:
                a('技能专精','武器专精',str(x.get('Id',i)),'p',('Skills','Mastering',i,'Progress'),0,10000,'float')
        for tid,name in self.traders.items():
            if tid not in p['TradersInfo'] or name=='X':continue
            ref=self.rt/DB/'traders'/tid/'base.json'
            if not ref.is_file():continue
            levels=js(read(ref)).get('loyaltyLevels',[])
            if not levels:continue
            group=name if name!='Btr' else 'BTR 司机'
            for key,label,lo,hi,typ in [('standing','声望',-10,20,'float'),('salesSum','累计交易额',0,2000000000,'int'),('loyaltyLevel','忠诚等级',1,len(levels),'int'),('unlocked','解锁商人',0,1,'bool'),('dialogueAvailable','允许对话',0,1,'bool')]:
                field=a('商人关系',group,label,'p',('TradersInfo',tid,key),lo,hi,typ,note='可能由游戏按声望与等级重新计算' if key=='loyaltyLevel' else '')
                if key=='unlocked':self.quick('开放常规交易',field,True)
                if key=='loyaltyLevel' or (key=='standing' and field and float(self.fields[field]['value'])<2):self.quick('提升商人关系',field,hi if key=='loyaltyLevel' else 2)
    def template_fields(self,tid):
        req(hasattr(self,'runtimeLinks') and RULEFILE in self.docs,'请启用新版 Optional 服务端扩展。')
        req(tid in self.names and tid not in CURRENCY and re.fullmatch('[a-f0-9]{24}',tid),'不支持该模板。')
        props=self.items[tid]['_props']
        saved=self.doc(RULEFILE)['items'].get(tid,{})
        fields=[]
        for attr,title,lo,hi,typ in [
            ('Weight','重量（kg）',0,1000,'float'),('Ergonomics','人机工效',-200,200,'float'),
            ('RecoilForceUp','垂直后坐力',0,3000,'float'),('RecoilForceBack','水平后坐力',0,3000,'float'),
            ('MaxDurability','最大耐久',1,10000,'float'),('MaxHpResource','医疗资源',1,10000,'int'),
            ('Damage','弹药伤害',1,2000,'float'),('PenetrationPower','穿透力',0,200,'int'),
            ('ArmorDamage','护甲伤害',0,1000,'float'),('BaseMalfunctionChance','基础故障率',0,1,'float'),
            ('armorClass','防护等级',1,6,'int'),('StackMaxSize','堆叠上限',2,1000000,'int')]:
            base=self.originalStacks.get(tid,props.get(attr)) if attr=="StackMaxSize" else props.get(attr)
            if type(base) not in (int,float) or not lo<=base<=hi:continue
            current=saved.get(attr,base)
            if attr in ('MaxDurability','MaxHpResource','StackMaxSize'):lo=max(base,current)
            path=('items',tid,attr)
            key='settings/' + '.'.join(path)
            if key not in self.fields:
                key=self.add('物品模板',self.names[tid],title,RULEFILE,path,lo,hi,typ,
                             note=f'{attr} · 原版 {base}',virtual=current)
            if key:
                self.runtimeLinks[key]=path
                fields.append(self.fields[key])
        return fields

    def runtime_fields(self):
        self.runtimeLinks={}
        if not (self.rt/RULEFILE).is_file() or not (self.rt/RULEFILE).with_name('SPTWorkshop.Rules.dll').is_file():return
        data=self.doc(RULEFILE)
        grids=data['grids']
        req(isinstance(grids,dict),'扩展设置无效')
        for obj in self.inv['items']:
            if obj.get('_id')==self.inv['stash']:title='当前仓库'
            elif obj.get('parentId')==self.inv.get('equipment') and self.inv.get('equipment') and obj.get('slotId') in ('Pockets','SecuredContainer'):
                title='口袋' if obj['slotId']=='Pockets' else '安全箱'
            else:continue
            tid=obj['_tpl']
            for g in self.items.get(tid,{}).get('_props',{}).get('Grids') or []:
                name=g.get('_name')
                if not name or '.' in name or (title=='口袋' and 'special' in name.lower()):continue
                for k,n in [('CellsH','宽度'),('CellsV','高度')]:
                    base=g['_props'][k[0].lower()+k[1:]]
                    old=grids.get(tid,{}).get(name,{}).get(k,base)
                    if not (whole(base) and whole(old) and 1<=base<=old<=200):continue
                    path=('grids',tid,name,k)
                    key=self.add('空间扩展',title,name+' · '+n,RULEFILE,path,old,200,virtual=old,note='原始 '+str(base)+' · 同款模板全局生效')
                    if key:self.runtimeLinks[key]=path

    def plan_runtime(self,parsed,edits,changes):
        for key,path in getattr(self,'runtimeLinks',{}).items():
            if key not in parsed:continue
            root=path[0]
            target=edits[RULEFILE].setdefault((root,),json.loads(enc(self.doc(RULEFILE)[root])))
            for k in path[1:-1]:target=target.setdefault(k,{})
            target[path[-1]]=parsed[key]
            f=self.fields[key]
            label=f['group']+' · '+f['title']
            changes.append(dict(name=label,old=f['value'],new=str(parsed[key]),file='扩展 · settings.json'))
            self.titles['rules'].append(label)

    def progression(self):
        self.progressNotes=[]
        self.prestigeKey=None
        if not self.who:return
        def template(path):
            try:
                self.raw[DB+path]=read(self.rt/DB/path)
                return js(self.raw[DB+path])
            except (OSError,ValueError):return None
        self.scav_fields()
        page='通行证与声望'
        p=self.pmc
        balance='BattlePassUniversalDocumentBalance'
        if (balance in p or 'BattlePassProgress' in p) and whole(p.get(balance,0)):
            self.add(page,'通用文件','通用文件余额','p',(balance,),0,2147483647,virtual=p.get(balance,0),
                     note='只改余额，奖励在游戏中领取')
        quotas=p.get('battlePassDocumentLimitData')
        if isinstance(quotas,dict):
            for k,d in quotas.items():
                if not isinstance(d,dict) or not k or '.' in k:continue
                total=d.get('totalLimit');left=d.get('remainingLimit')
                if whole(total) and whole(left) and left<=total:
                    self.add(page,'获取额度','剩余额度 · '+k,'p',('battlePassDocumentLimitData',k,'remainingLimit'),
                             0,total,note='保留原刷新时间')
        try:self.pass_summary(template('season/battlePass.json'))
        except (TypeError,KeyError,ValueError,AttributeError,IndexError):
            self.progressNotes.append('无法核对通行证模板或领取记录，已关闭一键补足。')
        info=p.get('Info',{})
        levels=info.get('PrestigeLevels')
        table=template('templates/prestige.json')
        elements=table.get('elements') if isinstance(table,dict) else table
        if (not isinstance(elements,list) or not elements or not all(isinstance(x,dict) and x.get('id') for x in elements)
            or len({str(x['id']) for x in elements})!=len(elements)
            or not isinstance(levels,dict) or not all(whole(levels.get(k)) and levels[k]<=len(elements) for k in ('regular','pve'))
            or any(info.get(k) not in (None,'regular','pve','pvp-season') for k in ('SelectedPrestigeGameMode','PrestigeGameMode'))
            or ('PrestigeLevel' in info and not whole(info['PrestigeLevel']))):
            self.progressNotes.append('无法核对声望等级表或模式，已暂停声望修改。')
            return
        self.prestigeKey=self.add(page,'声望','PvE 声望等级','p','Info.PrestigeLevels.pve',0,len(elements),
            note='修改时普通声望归零，切换至 PvE 展示')
        self.progressNotes.append(f"普通声望 {levels['regular']} · PvE {levels['pve']} / {len(elements)}。修改等级会同步展示模式，不发放声望奖励。")

    def pass_summary(self,table):
        passes=table['battlePasses']
        progress=self.pmc['BattlePassProgress']
        def indexed(data):
            if isinstance(data,list):
                result={x.get('battlePassId') or x.get('id') or x.get('_id'):x for x in data}
                req(len(result)==len(data) and None not in result,'重复编号')
                return result
            if 'battlePassId' in data:return {data['battlePassId']:data}
            return data
        passes=indexed(passes);entries=indexed(progress)
        candidates=[(key,p) for key,p in entries.items() if key in passes and p.get('completed',False) is False]
        req(len(candidates)==1,'无法定位当前通行证')
        key,entry=candidates[0]
        obtained=entry['obtainedRewardIds']
        req(isinstance(obtained,list) and len(set(obtained))==len(obtained),'领取记录异常')
        rewards={}
        pages=passes[key]['pages']
        for page in pages.values() if isinstance(pages,dict) else pages:
            for rid,r in indexed(page['rewards']).items():
                req(isinstance(rid,str) and rid and rid not in rewards and whole(r['cost']),'奖励异常')
                rewards[rid]=r['cost']
        req(rewards and set(obtained)<=rewards.keys(),'奖励不完整')
        cost=sum(rewards[k] for k in rewards.keys()-set(obtained))
        req(whole(cost),'余额超限')
        self.passCost=cost
        self.progressNotes.append(f'通行证 {len(pages)} 页 · 已领取 {len(obtained)} / {len(rewards)} · 剩余共需 {cost:,} 份通用文件。')

    def scav_fields(self):
        scav=self.doc(self.profile)['characters'].get('scav')
        if not isinstance(scav,dict) or not isinstance(scav.get('Info'),dict):return
        def add(group,title,path,lo,hi,kind='int',note=''):
            return self.add('玩家 Scav',group,title,self.profile,('characters','scav')+path,lo,hi,kind,note=note)
        info=scav['Info']
        if isinstance(info.get('Nickname'),str):
            add('基础信息','Scav 昵称',('Info','Nickname'),1,24,'text','下次生成时可能重置')
        if whole(info.get('Level')) and 1<=info['Level']<=len(self.levels) and whole(info.get('Experience')):
            add('基础信息','Scav 等级',('Info','Level'),1,len(self.levels),note='与累计经验二选一')
            add('基础信息','累计经验',('Info','Experience'),0,max(self.levels[-1],info['Experience']))
        for path,title in [(('Health','Hydration'),'水分'),(('Health','Energy'),'能量')]+[
                (('Health','BodyParts',k,'Health'),name+'生命') for k,name in BODY.items()]:
            try:cap=get(scav,path+('Maximum',))
            except (KeyError,TypeError):continue
            if type(cap) not in (int,float) or not 0<cap<=10000:continue
            try:value=get(scav,path+('Current',))
            except (KeyError,TypeError):continue
            if type(value) in (int,float):add('生存状态',title,path+('Current',),0,cap,'float')

    def sync_progress(self,parsed,edits,changes):
        if getattr(self,'prestigeKey',None) and self.prestigeKey in parsed:
            info=self.pmc['Info'];target=parsed[self.prestigeKey]
            linked=[(('PrestigeLevels','regular'),0)]
            for k in ('SelectedPrestigeGameMode','PrestigeGameMode','PrestigeLevel'):
                if k in info:linked.append(((k,),target if k=='PrestigeLevel' else 'pve'))
            for path,value in linked:
                old=get(info,path)
                if old==value:continue
                edits[self.profile][('characters','pmc','Info')+path]=value
                changes.append(dict(name='声望联动 · '+'.'.join(path),old=str(old),new=str(value),file='角色存档'))

    def hideout(self):
        hideout=self.pmc.get('Hideout')
        areas=hideout.get('Areas') if isinstance(hideout,dict) else None
        if not isinstance(areas,list) or not areas:return
        # Read-only stage metadata participates in the preview fingerprint.
        path=DB+'hideout/areas.json'
        try:
            self.raw[path]=read(self.rt/path)
            definitions=js(self.raw[path])
            req(isinstance(definitions,list),'设施表格式错误')
        except (OSError,ValueError):
            self.notices.append('无法读取藏身处设施表，已跳过设施升级。')
            return
        def unique(rows):
            index={}
            for i,row in enumerate(rows):
                if not isinstance(row,dict) or type(row.get('type')) is not int:continue
                t=row['type']
                index[t]=None if t in index else (i,row)
            return index
        db=unique(definitions)
        self.facilities={}
        self.busy=set()
        production=hideout.get('Production') or {}
        if isinstance(production,dict) and any(isinstance(x,dict) for x in production.values()):
            recipe_path=DB+'hideout/production.json'
            try:
                self.raw[recipe_path]=read(self.rt/recipe_path)
                data=js(self.raw[recipe_path])
                recipes={r['_id']:r['areaType'] for r in data['recipes']}
                for key,job in production.items():
                    if isinstance(job,dict):
                        self.busy.add(recipes.get(job.get('RecipeId') or job.get('recipeId') or key))
            except (OSError,ValueError,KeyError,TypeError):
                self.busy.add(None)
        for t,entry in unique(areas).items():
            if not entry or not db.get(t) or not 0<=t<len(AREA_NAMES):continue
            i,area=entry
            spec=db[t][1]
            stages=spec.get('stages')
            level=area.get('level')
            if spec.get('enabled') is not True or not isinstance(stages,dict):continue
            if type(level) is not int or level<0 or str(level) not in stages:continue
            if type(area.get('constructing')) is not bool or type(area.get('completeTime')) is not int or area['completeTime']<0:continue
            self.facilities[t]=(i,area,spec)
        for t,(i,area,spec) in self.facilities.items():
            if t in (21,22,25):continue
            stages=spec['stages']
            # A missing stage breaks the chain of cumulative bonuses.
            levels=[]
            for n in range(len(stages)):
                stage=stages.get(str(n))
                if not isinstance(stage,dict) or (n and stage.get('autoUpgrade') is not False):break
                if t==24 and (25 not in self.facilities or str(n) not in self.facilities[25][2]['stages']):break
                if t==3 and n==0:continue
                levels.append(str(n))
            if str(area['level']) not in levels or len(levels)<2:continue
            note='可选等级 '+levels[0]+' – '+levels[-1]
            if area['constructing']:note+=' · 修改后结束施工'
            if t==24:note+=' · 同步副面'
            self.add('藏身处设施','设施等级',AREA_NAMES[t],'p',('Hideout','Areas',i,'level'),
                     int(levels[0]),int(levels[-1]),'enum',note,levels,tag='设施等级')

    def plan_facilities(self,targets,ops,changes,ids):
        pmc=self.pmc
        root=('characters','pmc')
        inventory=pmc['Inventory']
        items=inventory['items']
        index={x['_id']:i for i,x in enumerate(items)}
        links=dict(inventory.get('hideoutAreaStashes') or {})
        bonuses=list(pmc.get('Bonuses') or [])
        energy=0
        additions=[]
        removed=DropRows()
        def children(uid):
            return [x for x in items if x.get('parentId')==uid]
        def container(t,spec,old,new):
            uid=links.get(str(t),spec.get('_id'))
            title=AREA_NAMES[t]
            req(uid and uid!=inventory.get('stash') and uid!=inventory.get('equipment'),title+'的容器关联异常。')
            if uid in index:
                item=items[index[uid]]
                # Some editions already include a level-one stand at level zero.
                expected=old or spec['stages']['1'].get('container')
                req(item['_tpl']==expected and not item.get('parentId'),title+'容器模板不匹配。')
            elif old:raise ValueError(title+'原容器缺失。')
            if targets[t]<self.facilities[t][1]['level']:
                if t!=26:req(not children(uid),'请先清空'+title+'再降级。')
            if new:
                req(new in self.items,title+'缺少物品模板。')
                links[str(t)]=uid
                if uid in index:ops[BAG+(index[uid],'_tpl')]=new
                else:
                    req(uid not in ids,title+'容器标识冲突。')
                    ids.add(uid)
                    additions.append(dict(_id=uid,_tpl=new))
            else:
                links.pop(str(t),None)
                removed.add(index[uid])
            if t!=26:return
            slots=[s['_name'] for s in self.items[new]['_props']['Slots']] if new else []
            req(not new or slots,'装备架缺少槽位。')
            for stand in children(uid):
                if stand.get('slotId') in slots:continue
                req(stand['_tpl']=='55d7217a4bdc2d86028b456d','装备架存在未知物品。')
                for pocket in children(stand['_id']):
                    req(pocket.get('slotId')=='Pockets' and not children(pocket['_id']),'请先清空要移除的装备架。')
                    removed.add(index[pocket['_id']])
                removed.add(index[stand['_id']])
            for slot in slots:
                if any(x.get('slotId')==slot for x in children(uid)):continue
                pocket=next((x for x in children(inventory['equipment']) if x.get('slotId')=='Pockets'),None)
                req(pocket,'缺少角色口袋模板，无法创建装备架。')
                stand=fresh(ids)
                additions.extend([dict(_id=stand,_tpl='55d7217a4bdc2d86028b456d',parentId=uid,slotId=slot),
                                  dict(_id=fresh(ids),_tpl=pocket['_tpl'],parentId=stand,slotId='Pockets')])
        if 24 in targets:targets[25]=targets[24]
        if (6 in targets or 7 in targets) and all(t in self.facilities for t in (6,7,22)):
            wall=self.facilities[22]
            if wall[1]['level']==0 and '3' in wall[2]['stages'] and all(targets.get(t,self.facilities[t][1]['level'])>=1 for t in (6,7)):
                targets[22]=3
        for t,new in targets.items():
            i,area,spec=self.facilities[t]
            old=area['level']
            stages=spec['stages']
            path=root+('Hideout','Areas',i)
            if new<old:
                req(t not in self.busy and None not in self.busy,'有相关或无法识别的制作记录，请先完成并领取产物再降级。')
                req(not any(s.get('item') or s.get('Item') for s in area.get('slots') or []),
                    '请先取出'+AREA_NAMES[t]+'中的物品再降级。')
            ops[path+('level',)]=new
            ops[path+('constructing',)]=False
            ops[path+('completeTime',)]=0
            label=AREA_NAMES[t]+('（结束施工）' if area['constructing'] else '')
            changes.append(dict(name='设施等级 / '+label,old=str(old),new=str(new),file='角色存档'))
            self.titles[self.who].append(label)
            if t==22:continue
            before,after=stages[str(old)],stages[str(new)]
            if before.get('container') or after.get('container'):
                container(t,spec,before.get('container'),after.get('container'))
            for n in range(min(old,new)+1,max(old,new)+1):
                for bonus in stages[str(n)].get('bonuses',[]):
                    bid=bonus.get('id')
                    req(bid,'设施加成缺少标识。')
                    found=next((b for b in bonuses if b.get('id')==bid),None)
                    if new>old and found is None:
                        value=dict(bonus)
                        if value.get('type')=='TextBonus':
                            for k in ('passive','production','visible'):value.pop(k,None)
                        bonuses.append(value)
                        if value['type']=='MaximumEnergyReserve':energy+=value['value']
                    elif new<old and found is not None:
                        bonuses.remove(found)
                        if found['type']=='MaximumEnergyReserve':energy-=found['value']
            if t==3:
                def stash_tpl(stage):
                    return next((b.get('templateId') for b in stage.get('bonuses',[]) if b['type']=='StashSize'),None)
                tpl=stash_tpl(after)
                pos=index[inventory['stash']]
                req(tpl and items[pos]['_tpl']==stash_tpl(before),'当前仓库为特殊模板，无法安全切换等级。')
                grid=next((g['_props'] for g in self.items.get(tpl,{}).get('_props',{}).get('Grids',[]) if g['_name']=='hideout'),{})
                req(grid.get('cellsV',0)>=self.start and grid.get('cellsH',0)>=self.width,'目标仓库空间不足，请先整理仓库。')
                ops[BAG+(pos,'_tpl')]=tpl
        if bonuses!=(pmc.get('Bonuses') or []):ops[root+('Bonuses',)]=bonuses
        if links!=(inventory.get('hideoutAreaStashes') or {}):ops[root+('Inventory','hideoutAreaStashes')]=links
        if energy:
            path=root+('Health','Energy')
            health=pmc['Health']['Energy']
            maximum=health['Maximum']+energy
            req(maximum>0,'角色能量上限异常。')
            ops[path+('Maximum',)]=maximum
            if ops.get(path+('Current',),health['Current'])>maximum:
                req(path+('Current',) not in ops,'角色能量超过降级后的上限。')
                ops[path+('Current',)]=maximum
            changes.append(dict(name='能量上限',old=display(health['Maximum']),new=display(maximum),file='角色存档'))
        for i,item in enumerate(additions,len(items)):ops[BAG+(i,)]=item
        return removed
    def inventory(self):
        self.inv=inv=self.pmc['Inventory']
        itemdata=read(self.rt/DB/'templates/items.json')
        self.catalog_hash=sha(itemdata)
        items=js(itemdata)
        self.originalStacks={}
        settings=self.rt/RULEFILE
        if settings.is_file() and settings.with_name('SPTWorkshop.Rules.dll').is_file():
            try:
                rules=self.doc(RULEFILE)
                for tid,row in rules.get('items',{}).items():
                    prop=items.get(tid,{}).get('_props',{})
                    old=prop.get('StackMaxSize');n=row.get('StackMaxSize')
                    if type(old)==type(n)==int and 2<=old<=n<=1000000:
                        self.originalStacks[tid]=old
                        prop['StackMaxSize']=n
            except (ValueError,TypeError,AttributeError,OSError):
                self.notices.append('无法读取扩展参数，请核对扩展配置。')
        locale=self.rt/DB/'locales/global'
        lang=js(read(locale/'ch.json')) if (locale/'ch.json').is_file() else js(read(locale/'en.json'))
        self.lang=lang
        self.items=items;self.stacks={};self.names={};self.goods={};self.catalog=[]
        book=js(read(self.rt/DB/'templates/handbook.json'))
        self.book_prices={r['Id']:r.get('Price') for r in book['Items']}
        self.icons=icon_info(book)
        self.kinds={t:items.get(rec.get('_parent'),{}).get('_name','') for t,rec in items.items()}
        self.bundles={};self.sizes={};self.disabled={}
        for preset in self.doc(G).get('ItemPresets',{}).values():
            parts=preset.get('_items') or []
            if not parts:continue
            first=parts[0];tid=first['_tpl']
            if first.get('_id')!=preset.get('_parent') or (tid in self.bundles and preset.get('_encyclopedia')!=tid):continue
            seen=set()
            for j,it in enumerate(parts):
                if it.get('_tpl') not in items or it.get('_id') in seen or (j and (it.get('parentId') not in seen or not it.get('slotId'))):break
                seen.add(it['_id'])
            else:self.bundles[tid]=parts
        for tid,rec in items.items():
            if rec.get('_type')!='Item':continue
            name=lang.get(tid+' Name') or lang.get(tid+' ShortName') or rec.get('_name',tid)
            self.names[tid]=name
            prop=rec.get('_props',{});kind=self.kinds[tid]
            why='';note=''
            w,h,stack=[prop.get(k,0)for k in ('Width','Height','StackMaxSize')]
            if prop.get('QuestItem') or kind in ('QuestItem','DialogItem'):why='任务或剧情专用'
            elif kind=='BuiltInInserts':why='随防具装配的内衬'
            elif kind=='Dogtags':why='狗牌需要击杀和身份信息'
            elif kind not in TYPES or prop.get('NotShownInSlot'):why='场景或系统专用模板'
            elif not re.fullmatch('[a-f0-9]{24}',tid) or not all(type(v)==int and 0<v<=2000000000 for v in (w,h,stack)) or max(w,h)>20:why='模板规格异常'
            elif re.search(r'(?i)^(?:weapon_)?test_|(?:^|[ _-])(debug|dummy|settings)(?:$|[ _-])',rec.get('_name','')) or not (lang.get(tid+' Name') or lang.get(tid+' ShortName')):why='测试或未命名模板'
            elif kind=='AmmoBox':
                try:
                    slot=prop['StackSlots'][0];ammo=slot['_props']['filters'][0]['Filter'][0]
                    cap=items[ammo]['_props']['StackMaxSize'];amount=slot['_max_count']
                    req(self.kinds[ammo]=='Ammo' and cap>0 and 0<amount<=500 and slot['_name']=='cartridges','弹药模板异常')
                    parts=[dict(_id='box',_tpl=tid)]
                    for i,offset in enumerate(range(0,amount,cap)):
                        parts.append(dict(_id=str(i),_tpl=ammo,parentId='box',slotId='cartridges',location=i,upd=dict(StackObjectsCount=min(cap,amount-offset))))
                    self.bundles[tid]=parts;note=f'内含 {amount} 发'
                except (IndexError,KeyError,ValueError,TypeError):why='缺少装箱配置'
            elif tid in self.bundles:
                note='原厂预设 · '+str(len(self.bundles[tid])-1)+' 个配件'
            elif any(x.get('_required') for x in prop.get('Slots') or []):
                if kind in ('Armor','Helmet','PlateCarrier'):
                    parts=[dict(_id='armor',_tpl=tid)]
                    for slot in prop['Slots']:
                        if not slot.get('_required'):continue
                        opts=[x for f in slot['_props'].get('filters',[]) for x in f.get('Filter',[]) if self.kinds.get(x)=='BuiltInInserts']
                        if len(opts)!=1:why='缺少完整防具预设';break
                        parts.append(dict(_id=str(len(parts)),_tpl=opts[0],parentId='armor',slotId=slot['_name']))
                    if not why:self.bundles[tid]=parts;note='带固定内衬'
                elif kind in ('AssaultRifle','MarksmanRifle') and rec.get('_name') in ('weapon_x_products_x17_scar_17_762x51','weapon_theakguy_ak50_127x99'):
                    parts=self.basic_assembly(tid)
                    if parts:
                        self.bundles[tid]=parts
                        note='基础组装 · '+str(len(parts)-1)+' 个配件'
                    else:why='必需配件缺失或冲突'
                elif prop.get('weapClass'):why='缺少完整武器预设'
                else:note='独立配件'
            if why:self.disabled[tid]=why
            else:
                self.goods[tid]=prop
                for part in self.bundles.get(tid,[])[1:]:
                    info=items[part['_tpl']]['_props']
                    w+=sum(max(0,int(info.get('ExtraSize'+side) or 0))for side in ('Left','Right'))
                    h+=sum(max(0,int(info.get('ExtraSize'+side) or 0))for side in ('Up','Down'))
                self.sizes[tid]=(w,h)
            self.catalog.append(dict(id=tid,name=name,cat='仅供查询' if why else TYPES[kind],stack=stack,w=w,h=h,
                keyword=(lang.get(tid+' ShortName')or '')+' '+rec.get('_name',''),icon=self.icons.get(tid,''),note=note,reason=why))
        self.catalog.sort(key=lambda x:(bool(x['reason']),x['cat']!='货币',x['cat'],x['name']))
        ls=inv['items'];sid=inv['stash'];self.byid={x['_id']:x for x in ls}
        req(len(ls)==len(self.byid),'仓库存在重复物品标识，暂停编辑。')
        storeitem=self.byid.get(sid,{})
        grids=items.get(storeitem.get('_tpl'),{}).get('_props',{}).get('Grids',[])
        self.grid=next((g['_props']for g in grids if g.get('_name')=='hideout'),{})
        if RULEFILE in self.docs and self.grid:
            self.grid=self.grid.copy()
            override=self.docs[RULEFILE].get('grids',{}).get(storeitem['_tpl'],{}).get('hideout',{})
            for k in ('CellsH','CellsV'):
                field=k[0].lower()+k[1:];n=override.get(k)
                if type(n)==int and self.grid[field]<=n<=200:self.grid[field]=n
        self.width=self.grid.get('cellsH',0);self.height=self.grid.get('cellsV',0)
        self.stock=[]
        byparent=defaultdict(list)
        for x in ls:byparent[x.get('parentId')].append(x)
        def extra(uid,seen):
            req(uid not in seen,'物品出现循环引用，无法计算尺寸。')
            seen.add(uid)
            # Conservatively reserve possible protrusions. Only place new objects in fully unused bottom rows.
            amount=0
            for child in byparent[uid]:
                props=items.get(child['_tpl'],{}).get('_props',{})
                if not props:return self.height
                amount+=sum(max(0,int(props.get('ExtraSize'+d,0))) for d in ('Left','Right','Up','Down'))
                amount+=extra(child['_id'],seen)
            return amount
        self.start=0
        for i,x in enumerate(ls):
            if x.get('parentId')!=sid:continue
            tid=x['_tpl'];prop=items.get(tid,{}).get('_props',{})
            loc=x.get('location'); upd=x.get('upd')or {}
            if not isinstance(loc,dict) or not prop or 'y' not in loc or 'x' not in loc or x.get('slotId')!='hideout':
                self.start=self.height;continue
            y,xpos=loc['y'],loc['x']
            h=prop['Width' if loc.get('r')in(1,'Vertical') else 'Height']
            if byparent[x['_id']] and (prop.get('Slots') or prop.get('Chambers')):h+=extra(x['_id'],set())
            self.start=max(self.start,y+h)
            count=upd.get('StackObjectsCount',1)
            title=self.names.get(tid,tid);pos=f'第 {y+1} 行 · 第 {xpos+1} 列'
            self.stock.append((tid,i,title,pos,count))
            group='货币堆叠' if tid in CURRENCY else '仓库物品'
            def additem(k,label,lo=0,hi=1,typ='int',default=None):
                path=('Inventory','items',i,'upd')+tuple(k.split('.'))
                key=self.add('仓库管理',group,title+' · '+label,'p',path,lo,hi,typ,note=pos,virtual=default,tag='搜刮标记' if typ=='bool' else '')
                if key:
                    if k=='Repairable.Durability':self.quick('无损修复',key,hi)
                    self.stacks[key]=i
                    self.fields[key].update(tpl=tid,icon=self.icons.get(tid,''))
            if prop.get('StackMaxSize',1)>1:additem('StackObjectsCount','数量',1,prop['StackMaxSize'],default=count)
            if 'Repairable'in upd:additem('Repairable.Durability','耐久',0,upd['Repairable']['MaxDurability'],'float')
            if 'MedKit'in upd:additem('MedKit.HpResource','医疗余量',0,prop.get('MaxHpResource',1),'float')
            if 'Key'in upd:additem('Key.NumberOfUsages','已用次数',0,prop.get('MaximumNumberOfUsage',0))
            if tid not in CURRENCY:additem('SpawnedInSession','战局内发现',typ='bool',default=bool(upd.get('SpawnedInSession')))
        self.room=max(0,self.height-self.start)*self.width
        self.stash=f'货币可直接输入目标总额，含仓库内的容器，不含随身装备    ·    底部可用 {self.room} 格'
        self.index_stock(byparent)
        positions={x['_id']:i for i,x in enumerate(ls)}
        for row in self.stockRows:
            if row['cat']!='容器内部':continue
            x=self.byid[row['uid']]
            rep=(x.get('upd') or {}).get('Repairable') or {}
            if not isinstance(rep,dict) or type(rep.get('MaxDurability')) not in (float,int):continue
            i=positions[row['uid']]
            field=self.add('仓库管理','容器内装备',row['name']+' · 耐久','p',('Inventory','items',i,'upd','Repairable','Durability'),0,rep['MaxDurability'],'float',note=row['pos'])
            if field:
                self.stacks[field]=i
                self.quick('无损修复',field,rep['MaxDurability'])
        self.indexed=True
        self.currency_fields()

    def currency_fields(self):
        self.piles=defaultdict(list)
        indices={item['_id']:i for i,item in enumerate(self.inv['items'])}
        for row in self.stockRows:
            if row['id'] in CURRENCY:self.piles[row['id']].append((indices[row['uid']],row))
        for tid,name in CURRENCY.items():
            if tid not in self.goods or not self.width or not self.height:continue
            limit=self.goods[tid]['StackMaxSize']
            piles=self.piles[tid]
            if any(row['children'] or type(row['qty'])!=int or not 1<=row['qty']<=limit for _,row in piles):
                self.notices.append(name+'堆叠异常，已停用总额编辑。')
                continue
            total=sum(row['qty'] for _,row in piles)
            key=self.add('仓库管理','货币余额',name,'p',('Inventory','currencyTotal',tid),0,2147483647,
                         note=f'每堆上限 {limit:,}',virtual=total)
            if key:self.fields[key].update(source='Inventory.items · '+tid,tpl=tid,icon=self.icons.get(tid,''))
        # SPT 5.0 treats a missing or null PMC balance as zero.
        tc=self.pmc.get('TarCoinBalance')
        if tc is None or (type(tc)==int and 0<=tc<=2147483647):
            self.add('仓库管理','货币余额','TarCoin (TC)','p','TarCoinBalance',0,2147483647,
                     note='当前 PMC 的商店余额',virtual=tc or 0)
        else:self.notices.append('TarCoinBalance 格式异常，已停用 TC 编辑。')

    def plan_currency(self,balances,ops):
        dropped=DropRows()
        extra=[]
        for tid,target in balances.items():
            limit=self.goods[tid]['StackMaxSize']
            piles=self.piles[tid]
            delta=target-sum(row['qty'] for _,row in piles)
            def found(pair):
                return bool((self.inv['items'][pair[0]].get('upd') or {}).get('SpawnedInSession'))
            for i,row in sorted(piles,key=found):
                if not delta:break
                old=row['qty']
                if delta>0 and found((i,row)):continue
                minimum=0 if row['uid'] in self.removable else 1
                new=max(minimum,min(limit,old+delta))
                if new==old:continue
                delta-=new-old
                if not new:dropped.add(i)
                elif self.inv['items'][i].get('upd') is None:ops[BAG+(i,'upd')]={'StackObjectsCount':new}
                else:ops[BAG+(i,'upd','StackObjectsCount')]=new
            req(delta>=0,CURRENCY[tid]+'有被收藏或引用的钱堆，无法减至该金额。')
            req(delta<=limit*400,'单次最多新增 400 堆，请减少目标金额。')
            while delta:
                amount=min(delta,limit*300,2000000000)
                extra.append(dict(id=tid,qty=amount))
                delta-=amount
        return dropped,extra

    def basic_assembly(self,tid):
        parts=[dict(_id='base',_tpl=tid)]
        occupied={tid}
        blocked=set(self.items[tid]['_props'].get('ConflictingItems') or [])
        for parent in parts:
            for slot in self.items[parent['_tpl']]['_props'].get('Slots') or []:
                if not slot.get('_required') and slot['_name']!='mod_magazine':continue
                filters=slot['_props']['filters']
                if len(filters)!=1 or len(parts)>32:return None
                options=filters[0]
                for child in options.get('Filter',[]):
                    if child in blocked or child in occupied or child in (options.get('ExcludedFilter') or []):continue
                    record=self.items.get(child,{})
                    if record.get('_type')!='Item' or record['_props'].get('QuestItem'):continue
                    conflicts=record['_props'].get('ConflictingItems') or []
                    if occupied.intersection(conflicts):continue
                    parts.append(dict(_id=str(len(parts)),_tpl=child,parentId=parent['_id'],slotId=slot['_name']))
                    occupied.add(child)
                    blocked.update(conflicts)
                    break
                else:return None
        return parts
    def index_stock(self,children):
        self.removable={}; self.stockRows=[]
        # Inventory references elsewhere in the save (insurance, favorites, shortcuts, etc.) stay intact.
        refs=set()
        def scan(v):
            if v is self.inv['items']:return
            if isinstance(v,dict):
                for k,x in v.items():scan(k);scan(x)
            elif isinstance(v,list):
                for x in v:scan(x)
            elif isinstance(v,str) and v in self.byid:refs.add(v)
        scan(self.doc(self.profile))
        nodes=set()
        def collect(it,path,selectable,depth):
            uid=it['_id'];tpl=it['_tpl']
            req(depth<=48 and uid not in nodes,'仓库容器层级异常。')
            nodes.add(uid)
            group={uid}
            name=self.names.get(tpl,tpl)
            grids={g.get('_name')for g in self.items.get(tpl,{}).get('_props',{}).get('Grids',[]) or []}
            for ch in children[uid]:
                loc=ch.get('location')
                nested=selectable and ch.get('slotId')in grids and isinstance(loc,dict)
                where=path+' › '+name
                if nested:where+=f" ({loc.get('x',0)+1},{loc.get('y',0)+1})"
                group.update(collect(ch,where,nested,depth+1))
            if selectable:
                reason='存在保险、收藏或其他存档引用' if refs.intersection(group) else ''
                if not reason:self.removable[uid]=group
                count=(it.get('upd')or {}).get('StackObjectsCount',1)
                self.stockRows.append(dict(id=tpl,uid=uid,name=name,cat='容器内部' if depth else '仓库顶层',pos=path,
                    qty=count,children=len(group)-1,icon=self.icons.get(tpl,''),reason=reason))
            return group
        for tid,i,title,pos,count in self.stock:collect(self.inv['items'][i],pos,True,0)
        self.stockRows.sort(key=lambda x:x['cat']!='仓库顶层')
    def remove_plan(self,remove,changes,parsed):
        if not remove:return
        req(self.profile and isinstance(remove,list) and self.removable,'未选择可移除的物品。')
        dropped=set();mapped={x['uid']:x for x in self.stockRows}
        for uid in remove:
            req(uid in self.removable,'物品无法移除，可能已移动或仍被引用。')
            group=self.removable[uid]
            req(dropped.isdisjoint(group),'不能同时删除容器和其中的物品。请只选其中一项。')
            dropped.update(group)
            x=mapped[uid]
            self.titles[self.who].append('移除 '+x['name']+' × '+str(x['qty']))
            changes.append(dict(name='移除 · '+x['name']+'  '+x['pos'],old='× '+str(x['qty']),new='连同 '+str(x['children'])+' 项' if x['children'] else '整堆移除',file='角色存档'))
            for child in sorted(group-{uid}):
                sub=self.byid[child];tpl=sub['_tpl'];qty=(sub.get('upd') or {}).get('StackObjectsCount',1)
                changes.append(dict(name='    └ '+self.names.get(tpl,tpl),old='× '+str(qty),new='随上项移除',file='角色存档'))
        rows=DropRows(i for i,x in enumerate(self.inv['items']) if x['_id']in dropped)
        req(not any(self.stacks.get(k) in rows for k in parsed),'同一件物品已修改数值，请先撤下删除或重置修改。')
        return rows
    def grant(self,cart,mailbox=None,ids=None,balances=False,reward=False):
        if not cart:return []
        req(self.profile and self.goods and isinstance(cart,list),'找不到可用角色或物品。')
        mail=mailbox is not None
        req(mail or (self.width and self.height),'找不到可用仓库。')
        slots=set();add=[];roots=0
        if ids is None:ids=set(self.byid)
        for line in cart:
            tid=line['id'];req(tid in self.goods,'该模板不能作为独立物品发放。')
            p=self.goods[tid];stack=p['StackMaxSize'];cnt=num(line['qty'],1,min(2000000000,stack*300))
            found=bool(line.get('fir')) and self.kinds[tid]!='Money'
            self.titles[self.who].append(('邮件附件 ' if mail else '新增 ')+self.names[tid]+' × '+str(cnt))
            while cnt:
                roots+=1
                req(roots<=(80 if mail else 400),'单封邮件最多 80 堆附件。' if mail else '单次最多加入 400 个物品堆。')
                w,h=self.sizes[tid];chosen=None
                if reward:
                    for part in line['parts'][1:]:
                        props=self.items[part['_tpl']]['_props']
                        w+=sum(max(0,int(props.get('ExtraSize'+d) or 0)) for d in ('Left','Right'))
                        h+=sum(max(0,int(props.get('ExtraSize'+d) or 0)) for d in ('Up','Down'))
                if not mail:
                    rows=range(self.start,self.height-h+1) if balances else range(self.height-h,self.start-1,-1)
                    for y in rows:
                        for x in range(self.width-w+1):
                            cells={(x+dx,y+dy) for dx in range(w)for dy in range(h)}
                            if slots.isdisjoint(cells):chosen=(x,y);slots|=cells;break
                        if chosen:break
                    req(chosen is not None,'仓库底部连续空格不足，无法放入 '+self.names[tid]+'。请整理仓库、减少数量或改用物资邮件。')
                bundle=line['parts'] if reward else self.bundles.get(tid) or [dict(_id='root',_tpl=tid)]
                ids_new={q['_id']:fresh(ids) for q in bundle}
                take=min(stack,cnt)
                for j,q in enumerate(bundle):
                    req(len(add)<2000,'一次包含的配件过多，请分批操作。')
                    tpl=q['_tpl'];pr=self.items[tpl]['_props']
                    upd=dict(q.get('upd')or {})
                    it=dict(_id=ids_new[q['_id']],_tpl=tpl)
                    if j:
                        it.update(parentId=ids_new[q['parentId']],slotId=q['slotId'])
                        if 'location'in q:it['location']=q['location']
                    else:
                        upd['StackObjectsCount']=take
                        it.update(parentId=mailbox if mail else self.inv['stash'],slotId='main' if mail else 'hideout')
                        if not mail:it['location']=dict(x=chosen[0],y=chosen[1],r=0,isSearched=True)
                    if found:upd['SpawnedInSession']=True
                    else:upd.pop('SpawnedInSession',None)
                    if pr.get('MaxHpResource',0)>0:upd['MedKit']={'HpResource':pr['MaxHpResource']}
                    if pr.get('MaximumNumberOfUsage',0)>0:upd['Key']={'NumberOfUsages':0}
                    if pr.get('MaxDurability',0)>0:upd['Repairable']={'Durability':pr['MaxDurability'],'MaxDurability':pr['MaxDurability']}
                    if pr.get('MaxRepairResource',0)>0:upd['RepairKit']={'Resource':pr['MaxRepairResource']}
                    if pr.get('MaxResource',0)>0:
                        if self.kinds[tpl] in ('Food','Drink'):upd['FoodDrink']={'HpPercent':pr['MaxResource']}
                        elif self.kinds[tpl]=='Fuel':upd['Resource']={'Value':pr['MaxResource']}
                    if upd:it['upd']=upd
                    add.append(it)
                cnt-=take
        return add
    def mail_plan(self,mail,edits,changes,ids):
        if not mail:return 0
        req(self.profile and self.goods and isinstance(mail,dict),'请选择收件角色。')
        text=mail.get('text','')
        req(isinstance(text,str) and 0<len(text.strip())<=240 and all(c.isprintable() and c not in '<>' for c in text),'请输入 1 到 240 字的单行正文，不能包含尖括号或控制字符。')
        hours=num(mail.get('hours'),1,720)
        stash=fresh(ids)
        data=self.grant(mail.get('items'),stash,ids)
        req(data,'请至少选择一件邮件附件。')
        message=dict(_id=fresh(ids),uid=SYSTEM,type=7,dt=int(time.time()),text=text.strip(),hasRewards=True,rewardCollected=False,
            items=dict(stash=stash,data=data),maxStorageTime=hours*3600)
        profile_data=self.doc(self.profile);dialogs=profile_data.get('dialogues',{})
        req(isinstance(dialogs,dict),'角色邮件格式异常，无法追加。')
        path=('dialogues',SYSTEM)
        if SYSTEM in dialogs:
            old=dialogs[SYSTEM]
            req(isinstance(old,dict) and old.get('_id')==SYSTEM and old.get('type')==7 and isinstance(old.get('messages'),list),'系统会话格式异常，已停止写入。')
            edits[path+('messages',len(old['messages']))]=message
            for key in ['new','attachmentsNew']:
                v=old.get(key,0)
                req(type(v)==int and 0<=v<2147483647,'系统邮件计数异常。')
                edits[path+(key,)]=v+1
        else:
            thread=dict(_id=SYSTEM,type=7,pinned=False,messages=[message],new=1,attachmentsNew=1)
            if 'dialogues' in profile_data:edits[path]=thread
            else:edits[('dialogues',)]={SYSTEM:thread}
        changes.append(dict(name='系统邮件 · '+text.strip(),old='领取期限',new=str(hours)+' 小时',file='角色存档'))
        for order in mail['items']:
            tid=order['id']
            changes.append(dict(name='附件 · '+self.names[tid],old='游戏中领取',new='× '+str(order['qty'])+('  战局内发现' if order.get('fir') and self.kinds[tid]!='Money' else ''),file='角色存档'))
        return sum(it['parentId']==stash for it in data)
    def layout(self):
        req(0<self.width<=200 and 0<self.height<=200,'仓库规格无法核对。')
        children=defaultdict(list)
        for r in self.inv['items']:children[r.get('parentId')].append(r)
        cells=[]
        for i,r in enumerate(self.inv['items']):
            if r.get('parentId')!=self.inv['stash']:continue
            uid=r['_id'];tid=r['_tpl'];loc=r['location']
            req(r.get('slotId')=='hideout' and isinstance(loc,dict),'特殊仓库槽位不支持移动。')
            p=self.items[tid]['_props']
            w,h=p['Width'],p['Height']
            todo=list(children[uid]);seen=set()
            while todo:
                sub=todo.pop();sid=sub['_id']
                req(sid not in seen,'配件关系异常。');seen.add(sid)
                if isinstance(sub.get('location'),dict):continue
                cp=self.items[sub['_tpl']]['_props']
                w+=sum(max(0,cp.get('ExtraSize'+d) or 0) for d in ('Left','Right'))
                h+=sum(max(0,cp.get('ExtraSize'+d) or 0) for d in ('Up','Down'))
                todo.extend(children[sid])
            if loc.get('r') in (1,'Vertical'):w,h=h,w
            cells.append(dict(i=i,uid=uid,title=self.names.get(tid,tid),x=loc['x'],y=loc['y'],w=w,h=h,
                              qty=(r.get('upd') or {}).get('StackObjectsCount',1)))
        return cells

    def organize(self,action,ops,changes):
        if action=='sort':
            cells=self.layout()
            occupied=[0]*self.height;moves={};starts={}
            for c in sorted(cells,key=lambda v:(-v['h'],-v['w'],v['title'])):
                w,h=c['w'],c['h']
                req(0<w<=self.width and 0<h<=self.height,'物品尺寸超限。')
                mask=(1<<w)-1
                for n in range(starts.get((w,h),0),self.width*(self.height-h+1)):
                    y,x=divmod(n,self.width)
                    if x+w>self.width or any(row&(mask<<x) for row in occupied[y:y+h]):continue
                    for j in range(y,y+h):occupied[j]|=mask<<x
                    moves[c['uid']]=[x,y];starts[w,h]=n+1
                    break
                else:raise ValueError('现有空间无法完成自动排列，原布局已保留。')
            self.plan_layout(dict(moves=moves),ops,changes)
            return []
        req(action=='merge','整理操作无效。')
        groups=defaultdict(list);drop=[]
        for c in self.layout():
            uid=c['uid'];r=self.byid[uid];tid=r['_tpl']
            if self.removable.get(uid)!={uid} or set(r)-{'_id','_tpl','parentId','location','slotId','upd'}:continue
            u=r.get('upd') or {}
            cap=self.items[tid]['_props'].get('StackMaxSize',1)
            if set(u)-{'StackObjectsCount','SpawnedInSession'} or not 1<=c['qty']<cap:continue
            if type(c['qty'])!=int or type(cap)!=int or 'StackObjectsCount' not in u:continue
            groups[tid,cap,u.get('SpawnedInSession',False)].append(c)
        for (_,cap,_),group in groups.items():
            if len(group)<2:continue
            total=sum(c['qty'] for c in group)
            for c in group:
                n=min(total,cap);total-=n
                if n==0:drop.append(c['uid'])
                elif n!=c['qty']:
                    ops[BAG+(c['i'],'upd','StackObjectsCount')]=n
                    changes.append(dict(name='合堆 · '+c['title'],old=str(c['qty']),new=str(n),file='角色存档'))
        self.titles[self.who].append('合并堆叠')
        return drop

    def plan_layout(self,action,ops,changes):
        cells=self.layout()
        moves=action['moves']
        req(isinstance(moves,dict) and set(moves)<={c['uid'] for c in cells},'仓库物品已发生变化。')
        used=set()
        for c in cells:
            pair=moves.get(c['uid'],[c['x'],c['y']])
            x,y=pair;w,h=c['w'],c['h']
            req(all(type(n)==int for n in (x,y,w,h)) and 0<w<=self.width and 0<h<=self.height and
                0<=x<=self.width-w and 0<=y<=self.height-h,'物品超出仓库边界 '+c['title'])
            region={(a,b) for a in range(x,x+w) for b in range(y,y+h)}
            req(used.isdisjoint(region),'物品重叠或配件占格需要核对 '+c['title']);used.update(region)
            if [x,y]==[c['x'],c['y']]:continue
            for k,v in [('x',x),('y',y)]:
                if c[k]!=v:ops[BAG+(c['i'],'location',k)]=v
            changes.append(dict(name='移动 · '+c['title'],old=f"{c['x']+1}, {c['y']+1}",new=f'{x+1}, {y+1}',file='角色存档'))
        self.titles[self.who].append('仓库布局')

    def prepare(self,values,cart,remove=None,mail=None,task=None):
        self.titles=defaultdict(list);edits=defaultdict(dict);changes=[];parsed={}
        if task is not None:
            req(not (values or cart or remove or mail),'任务请单独预览和应用。')
            if 'organize' in task:remove=self.organize(task['organize'],edits[self.profile],changes)
            elif 'moves' in task:self.plan_layout(task,edits[self.profile],changes)
            else:cart=self.plan_task(task,edits[self.profile],changes)
        for tid in {k.split('.')[1] for k in values if k.startswith('settings/items.') and k.count('.')==2}:self.template_fields(tid)
        for k,x in values.items():
            req(k in self.fields,'不适配的设置，请重读当前版本。')
            v=self.fields[k];typ=v['kind'];f,path=self.links[k]
            if v['group']=='货币余额':
                req(re.fullmatch(r'[0-9]{1,10}',str(x)),v['title']+' 需要非负整数。')
            if typ=='bool':
                req(x in ('开启','关闭'),'开关值无效。');val=x=='开启'
            elif typ=='text':
                req(isinstance(x,str) and 1<=len(x)<=24 and x==x.strip() and x.isprintable(),'Scav 昵称限 1–24 个可见字符，首尾不能有空格。')
                val=x
            elif typ=='enum':
                req(x in v['options'],'枚举值无效');val=x
            else:
                try:val=num(x,v['min'],v['max'],typ=='int')
                except ValueError as err:raise ValueError(v['title']+'  ·  '+str(err))
            if display(val)==v['value']:continue
            parsed[k]=val
        for side in ('pmc','scav'):
            prefix='p/characters.'+side+'.Info.'
            lk=prefix+'Level';ek=prefix+'Experience'
            if lk not in parsed and ek not in parsed:continue
            req(lk in self.fields and ek in self.fields,'缺少等级或经验字段。')
            req(not(lk in parsed and ek in parsed),'等级和经验自动联动，同一角色请只改一项。')
            if lk in parsed:parsed[ek]=self.levels[parsed[lk]-1]
            else:parsed[lk]=bisect.bisect_right(self.levels,parsed[ek])
        self.sync_progress(parsed,edits,changes)
        for left,right in self.pairs:
            if not left or not right or (left not in parsed and right not in parsed):continue
            def final(k):return float(parsed.get(k,self.fields[k]['value']))
            req(final(left)<=final(right),self.fields[left]['group']+' · '+self.fields[left]['title']+' 不能高于上限。')
        self.plan_waves(parsed,edits,changes)
        self.plan_runtime(parsed,edits,changes)
        targets={};balances={}
        for k,val in parsed.items():
            if k in getattr(self,"waveLinks",{}) or k in getattr(self,"runtimeLinks",{}):continue
            v=self.fields[k];f,path=self.links[k]
            if display(val)==v['value']:continue
            if v['page']=='藏身处设施':
                targets[self.pmc['Hideout']['Areas'][path[4]]['type']]=int(val)
                continue
            if path[-1]=='SavageLockTime':val=0
            if path[-1] in ('overrideCraftTimeSeconds','overrideBuildTimeSeconds'):req(val!=0,'建造与制作时间请使用 -1 或正整数。')
            label=v['group']+' / '+v['title']
            if k in self.stacks:label+='  '+v['note']
            if path[2:4]==('Inventory','currencyTotal'):
                balances[path[-1]]=val
            elif k in self.stacks and not self.inv['items'][self.stacks[k]].get('upd'):
                edits[f].setdefault(path[:6],{})[path[6]]=val
            else:edits[f][path]=val
            self.titles[self.who if f==self.profile else 'rules'].append(v['title'])
            changes.append(dict(name=label,old=v['value'],new=display(val),file=Path(f).name if f!=self.profile else '角色存档'))
        ids=set(getattr(self,'byid',{}))
        dropped=self.remove_plan(remove,changes,parsed)
        if targets:
            req(not cart and not remove,'请将藏身处等级与仓库物品增删分开应用。')
            dropped=self.plan_facilities(targets,edits[self.profile],changes,ids)
        if balances:
            req(not targets and not remove and not cart,'货币总额请与藏身处等级、仓库新增或移除分开应用。')
            req(not any(k in self.stacks and self.fields[k]['tpl'] in balances for k in parsed),
                '同一币种请只修改总额或单堆数量。')
            dropped,extra=self.plan_currency(balances,edits[self.profile])
            additions=self.grant(extra,ids=ids,balances=True)
        else:additions=self.grant(cart,ids=ids,reward=task is not None)
        if dropped:edits.setdefault(self.profile,{})
        mailed=self.mail_plan(mail,edits[self.profile],changes,ids) if mail else 0
        if additions:
            for i,item in enumerate(additions,len(self.inv['items'])):
                edits[self.profile][('characters','pmc','Inventory','items',i)]=item
            for line in cart or []:
                changes.append(dict(name='新增 · '+self.names[line['id']],old='仓库底部',new='× '+str(line['qty'])+('  战局内发现' if line.get('fir') and self.kinds[line['id']]!='Money' else ''),file='角色存档'))
        req(bool(changes),'没有实际变化。')
        plans={}
        for f,ops in edits.items():
            raw=self.raw[f];patch=make_patch(raw,ops);out=transform(raw,patch)
            req(transform(out,patch,True)==raw,'回退预检失败，未写入。')
            after=js(out)
            for path,val in ops.items():req(get(after,path)==val,'字段写入预检失败。')
            if f==CFG+'weather.json':
                for weights in after['weather']['weatherPresetWeight'].values():req(sum(weights.values())>0,'至少保留一种非零的天气权重。')
            steps=[patch]
            if dropped and f==self.profile:
                delta=make_patch(out,{BAG:dropped})
                final=transform(out,delta)
                req(transform(final,delta,True)==out,'删除还原预检失败。')
                req(get(js(final),BAG)==[x for i,x in enumerate(get(after,BAG)) if i not in dropped],'物品删除预检失败。')
                steps.append(delta);out=final
            plans[f]=dict(a=sha(raw),b=sha(out),steps=steps,undo=False)
        if TC_KEY in parsed:plans[self.profile]['tcBefore']=int(self.fields[TC_KEY]['value'])
        return plans,dict(changes=changes,count=len(plans),stacks=sum(x['parentId']==self.inv['stash'] for x in additions),mailed=mailed,removed=len(dropped or ()),character=self.profile in plans)
    def task_table(self):
        if not hasattr(self,'taskTemplates'):
            raw=self.raw.get(DB+'templates/quests.json')
            data=js(raw) if raw else {}
            if isinstance(data,list):data={t['_id']:t for t in data}
            req(isinstance(data,dict),'任务表格式错误')
            self.taskTemplates=data
        return self.taskTemplates

    def tasks(self):
        table=self.task_table()
        existing=defaultdict(list)
        for row in self.pmc.get('Quests') or []:
            if isinstance(row,dict) and row.get('qid'):existing[row['qid']].append(row)
        parents,children=defaultdict(list),defaultdict(list)
        for key,t in table.items():
            for cond in t.get('conditions',{}).get('AvailableForStart') or []:
                if cond.get('conditionType')!='Quest':continue
                target=cond.get('target')
                for parent in (target if isinstance(target,list) else [target]):
                    if parent and parent not in parents[key]:
                        parents[key].append(parent);children[parent].append(key)
        rows=[]
        for key in dict.fromkeys([*existing,*table]):
            t=table.get(key,{})
            name=self.lang.get(key+' name') or self.lang.get(t.get('name')) or t.get('QuestName') or key
            entries=existing.get(key,[])
            status=quest_state(entries[0].get('status')) if len(entries)==1 else -1
            state=QUEST_LABELS[status] if status>=0 else ('记录异常' if entries else '未入档')
            conditions=[]
            for c in t.get('conditions',{}).get('AvailableForStart') or []:
                kind=c.get('conditionType')
                target=c.get('target','')
                if kind=='Quest':
                    values=c.get('status') or []
                    labels=' / '.join(QUEST_LABELS[quest_state(v)] if quest_state(v)>=0 else str(v) for v in values)
                    conditions.append(f'{target} · {labels}'+(f" · 等待 {c['availableAfter']} 秒" if c.get('availableAfter') else ''))
                else:conditions.append(f"{kind} {self.traders.get(str(target),target)} {c.get('compareMethod','')} {c.get('value','')}")
            rewards=[]
            for r in t.get('rewards',{}).get('Success') or []:
                kind=r.get('type','?');target=r.get('target','')
                desc=self.traders.get(str(target),target)
                if kind=='Item':
                    desc=' / '.join(dict.fromkeys(self.names.get(x.get('_tpl'),'?') for x in r.get('items',[]) if not x.get('parentId')))
                rewards.append(f"{REWARD_LABEL.get(kind,kind)} {desc} {r.get('value','')}".strip())
            rows.append(dict(id=key,title=name,state=state,code=status,parents=parents[key],children=children[key],
                             trader=self.traders.get(t.get('traderId'),'其他'),conditions=conditions,rewards=rewards,
                             fixedTask=key in table,paid=bool(entries and completed_before(entries[0]))))
        return rows

    def plan_task(self,action,ops,changes):
        req(getattr(self,'indexed',False) and isinstance(action,dict),'角色或任务不可用')
        key=action['id'];new=action['code'];sync=action.get('sync') is True
        table=self.task_table()
        req(key in table,'仅支持本地固定任务，重复任务请在游戏中处理。')
        t=table[key]
        records=[(i,q) for i,q in enumerate(self.pmc['Quests']) if q.get('qid')==key]
        req(len(records)==1,'任务缺失或重复，请核对存档。')
        i,row=records[0];old=quest_state(row.get('status'))
        req(type(new)==int and 0<=new<=9 and old>=0 and new!=old,'请选择不同的有效状态。')
        req(not completed_before(row) or new==4,'已有完成记录，请用历史撤销，避免重复领奖。')
        req(not sync or (old in (1,2,3) and new==4 and not completed_before(row)),'仅支持首次完成可接取、进行中或可交付的任务。')
        req(new!=9 or (row.get('availableAfter') or 0)>time.time(),'缺少有效等待时间，不能设为等待解锁。')
        base=('characters','pmc')
        name=self.lang.get(key+' name') or t.get('QuestName') or key
        def change(path,value,label):
            before=get(self.pmc,path)
            if before==value:return
            ops[base+path]=value
            changes.append(dict(name=label,old=str(before),new=str(value),file='角色存档'))
        timers=row.get('statusTimers')
        req(timers is None or isinstance(timers,dict),'任务时间记录异常')
        timers=dict(timers or {})
        named=any(k in QUEST_CODES for k in timers)
        timers[QUEST_CODES[new] if named else str(new)]=int(time.time())
        status=row['status']
        value=(QUEST_CODES[new] if status in QUEST_CODES else str(new)) if isinstance(status,str) else new
        updated=dict(row,status=value,statusTimers=timers)
        if new!=9:updated.pop('availableAfter',None)
        ops[base+('Quests',i)]=updated
        label=('完成并同步奖励' if sync else '仅改状态，不发奖励')+' · '+name
        changes.append(dict(name=label,old=QUEST_LABELS[old],new=QUEST_LABELS[new],file='角色存档'))
        self.titles[self.who].append(label)
        if not sync:return []
        orders=[];seen=set();delta=defaultdict(float);unlock=set()
        rewards=t.get('rewards',{}).get('Success')
        req(isinstance(rewards,list),'任务缺少奖励表，请在游戏内完成。')
        for r in rewards:
            kind=r['type'];target=r.get('target');rid=r.get('id')
            req(not rid or rid not in seen,'重复奖励编号，请检查模板。')
            seen.add(rid)
            if r.get('gameMode') and 'pve' not in r['gameMode']:
                changes.append(dict(name='不适用 · '+kind,old='游戏模式',new='跳过',file='角色存档'))
                continue
            editions=r.get('availableInGameEditions')
            if editions:
                edition=self.doc(self.profile).get('info',{}).get('edition')
                req(edition,'无法核对版本专属奖励。')
                if edition not in editions:
                    changes.append(dict(name='不适用 · '+kind,old='版本限定',new='跳过',file='角色存档'))
                    continue
            if kind=='Item':
                req(not r.get('isEncoded'),'编码物品请在游戏内领取。')
                parts=r['items'];roots=[x for x in parts if not x.get('parentId')]
                req(roots and len({x['_id'] for x in parts})==len(parts),'奖励物品结构异常')
                qty=0;used=0
                for root in roots:
                    group=[root];ids={root['_id']}
                    for part in parts:
                        if part.get('parentId') in ids:
                            req(part.get('slotId') and part['_tpl'] in self.items,'奖励配件模板不完整')
                            group.append(part);ids.add(part['_id'])
                    used+=len(group)
                    count=num((root.get('upd') or {}).get('StackObjectsCount',1),1,2000000000)
                    req(root['_tpl'] in self.goods,'物品无法安全发放：'+self.names.get(root['_tpl'],root['_tpl'])+'，请在游戏内完成。')
                    qty+=count
                    orders.append(dict(id=root['_tpl'],qty=count,fir=bool(r.get('findInRaid')),parts=group))
                req(used==len(parts) and qty==num(r.get('value',qty),1,2000000000),'奖励组件或数量不匹配，已取消。')
            elif kind=='Experience':delta[('Info','Experience')]+=num(r['value'],0,2000000000)
            elif kind=='TraderStanding':delta[('TradersInfo',target,'standing')]+=num(r['value'],-100,100,False)
            elif kind=='TraderUnlock':unlock.add(target)
            elif kind=='Skill':
                indexes=[j for j,x in enumerate(self.pmc['Skills']['Common']) if x['Id']==target]
                req(len(indexes)==1,'无法定位奖励技能 '+str(target))
                delta[('Skills','Common',indexes[0],'Progress')]+=num(r['value'],0,5100,False)
            elif kind in ('AssortmentUnlock','NotificationPopup'):
                changes.append(dict(name=REWARD_LABEL[kind],old='随任务状态',new='游戏判定' if kind=='AssortmentUnlock' else '不生成弹窗',file='角色存档'))
            else:raise ValueError('奖励需在游戏内处理：'+REWARD_LABEL.get(kind,kind)+'。本次未写入。')
        for path,diff in delta.items():
            value=round(get(self.pmc,path)+diff,6)
            if path[0]=='Info':
                req(0<=value<=2147483647,'经验值超出范围')
                change(path,int(value),'累计经验')
                change(('Info','Level'),bisect.bisect_right(self.levels,value),'角色等级')
            elif path[0]=='Skills':
                req(get(self.pmc,path)<=5100,'技能进度异常')
                change(path,min(value,5100),'技能 · '+self.pmc['Skills']['Common'][path[2]]['Id'])
            else:
                req(-100<=value<=100,'商人好感度超出范围')
                change(path,value,'好感度 · '+self.traders.get(path[1],path[1]))
        for tid in sorted(unlock):
            change(('TradersInfo',tid,'unlocked'),True,'解锁商人 · '+self.traders.get(tid,tid))
        return orders

    def materials(self):
        """Reserve saved stash quantities once, strict FIR before unrestricted needs."""
        issues=[]
        needs=[]
        p=self.pmc
        def skip(label,reason):
            issues.append(dict(title=str(label),detail=reason))
        def number(n):
            if type(n) is int:return n
            if type(n) is float and n.is_integer():return int(n)
            if isinstance(n,str) and n.isascii() and n.isdigit():return int(n)
            raise ValueError('数量或进度异常')
        def demand(label,kind,tid,qty,fir,condition):
            if not 0<qty<=2000000000 or type(fir) is not bool:
                skip(label,'数量或带勾条件异常');return
            name=self.names.get(tid,tid)
            if (condition.get('isEncoded') or condition.get('isFunctional') or condition.get('dogtagLevel')
                or condition.get('minDurability') or condition.get('maxDurability',100)!=100
                or condition.get('onlyScav') or condition.get('requiredLevel')):
                skip(label,f'{name} × {qty} · 需核对耐久、等级、编码或功能');return
            if tid not in self.items or not name:
                skip(label,f'缺少模板 {tid} × {qty}');return
            needs.append(dict(id=tid,name=name,kind=kind,source=label,required=qty,fir=fir))
        active=[q for q in p.get('Quests') or [] if str(q.get('status')) in ('2','Started')]
        counters=p.get('TaskConditionCounters') or {}
        templates={}
        if active:
            try:
                templates=js(self.raw[DB+'templates/quests.json'])
                if isinstance(templates,list):templates={t['_id']:t for t in templates}
                if not isinstance(templates,dict):raise ValueError()
            except (ValueError,KeyError,TypeError):
                templates={}
                skip('任务表不可用','固定任务未完整统计')
            for group in p.get('RepeatableQuests') or []:
                for task in group.get('activeQuests') or []:
                    if task.get('_id'):templates.setdefault(task['_id'],task)
        ids=[q.get('qid') for q in active]
        for q in active:
            key=q.get('qid')
            if not key or ids.count(key)>1:
                skip(key,'任务编号缺失或重复');continue
            tpl=templates.get(key)
            if not tpl:skip(key,'未找到本地任务模板');continue
            if tpl.get('enabled') is False or tpl.get('status') in ('Disabled','Inactive') or tpl.get('questStatus') in ('Disabled','Inactive'):continue
            label=self.lang.get(tpl.get('name')) or self.lang.get(key+' name') or tpl.get('QuestName') or key
            conditions=tpl.get('conditions',{}).get('AvailableForFinish')
            if not isinstance(conditions,list):skip(label,'缺少完成条件');continue
            seen=set()
            for c in conditions:
                if c.get('conditionType')=='WeaponAssembly':skip(label,'枪械组装需手动核对');continue
                if c.get('conditionType')!='HandoverItem':continue
                cid=c.get('id')
                if not cid or cid in seen:skip(label,'条件编号缺失或重复');continue
                seen.add(cid)
                if cid in (q.get('completedConditions') or []):continue
                try:
                    counter=counters.get(cid,{})
                    if (counter.get('sourceId') or counter.get('SourceId') or key)!=key:raise ValueError()
                    done=number(counter.get('value',counter.get('Value',0)))
                    required=number(c['value'])
                    if done<0 or required<=0:raise ValueError()
                    qty=required-done
                except (ValueError,TypeError,KeyError,AttributeError):
                    skip(label,'无法核对交付进度');continue
                if qty<=0:continue
                targets=c.get('target')
                if isinstance(targets,str):targets=[targets]
                if not isinstance(targets,list) or len(targets)!=1:
                    skip(label,'可替代材料需手动选择 × '+str(qty)+' · '+' / '.join(str(self.names.get(t,t)) for t in targets or []));continue
                demand(label,'任务',targets[0],qty,c.get('onlyFoundInRaid',False),c)
        if (p.get('Hideout') or {}).get('Areas') and not hasattr(self,'facilities'):
            skip('藏身处','设施表不可用')
        facilities=dict(getattr(self,'facilities',{}))
        if DB+'hideout/customAreas.json' in self.raw:
            try:
                custom=js(self.raw[DB+'hideout/customAreas.json'])
                for spec in (custom.values() if isinstance(custom,dict) else custom):
                    if spec.get('enabled') is not True:continue
                    for area in p['Hideout']['Areas']:
                        if area.get('type')==spec.get('type') and type(area.get('type')) is int:
                            facilities.setdefault(area['type'],(None,area,spec))
            except (ValueError,KeyError,TypeError,AttributeError):skip('自定义设施','模板读取不完整')
        for t,(_,area,spec) in facilities.items():
            if t==25 or area.get('constructing') or (area.get('completeTime') or 0)>0:continue
            level=area.get('level',0)+1
            stage=spec.get('stages',{}).get(str(level))
            if not stage or stage.get('autoUpgrade'):continue
            label=(AREA_NAMES[t] if 0<=t<len(AREA_NAMES) else str(t))+' → Lv.'+str(level)
            for c in stage.get('requirements') or []:
                if c.get('type')!='Item':continue
                try:qty=number(c.get('count'))
                except ValueError:skip(label,'材料数量异常');continue
                demand(label,'藏身处',c.get('templateId'),qty,c.get('isSpawnedInSession',False),c)
        pool=defaultdict(int)
        bad=set()
        for row in self.stockRows:
            tid=row['id']
            fir=(self.byid[row['uid']].get('upd') or {}).get('SpawnedInSession',False)
            cap=self.items[tid]['_props'].get('StackMaxSize',1)
            if type(row['qty'])!=int or not 0<row['qty']<=cap or type(fir)!=bool:bad.add(tid)
            else:pool[tid,fir]+=row['qty']
        rows=[]
        for r in sorted(needs,key=lambda n:not n['fir']):
            tid=r['id'];rest=r['required']
            if tid in bad:skip(r['source'],r['name']+' · 堆叠异常，请先体检');continue
            for flag in ([True] if r['fir'] else [False,True]):
                taken=min(rest,pool[tid,flag])
                pool[tid,flag]-=taken;rest-=taken
            r.update(missing=rest,allocated=r['required']-rest)
            if rest and (tid not in self.goods or (r['fir'] and self.kinds[tid]=='Money')):
                skip(r['source'],r['name']+' · 缺 '+str(rest)+'，请在游戏内获取');continue
            rows.append(r)
        return dict(rows=rows,issues=issues)

    def overview(self):
        """Read-only report. Never add display-only prices to the edit fingerprint."""
        if not self.who:return None
        p=self.pmc
        problems=[]
        def warn(title,detail):
            problems.append(dict(title=title,detail=str(detail)))
        def obj(x):return x if isinstance(x,dict) else {}
        def seq(x):return x if isinstance(x,list) else []
        def valid(x):return type(x) is int and x>=0
        info=p['Info']
        level,xp=info.get('Level'),info.get('Experience')
        progress='经验未知'
        if valid(xp) and self.levels:
            expected=bisect.bisect_right(self.levels,xp)
            if level!=expected:warn('等级与经验不符',f'累计经验对应 Lv.{expected}，请核对角色属性')
            progress=f'{xp:,} 经验 · '+(f'升级还需 {self.levels[expected]-xp:,}' if expected<len(self.levels) else '已达最高等级')
        else:warn('经验无法核对','请检查 Info.Experience 和经验表')
        summary=[f"{info.get('Nickname')}   Lv.{level}     {progress}"]
        quests,seen=defaultdict(int),set()
        for q in seq(p.get('Quests')):
            q=obj(q);uid=q.get('qid')
            if not isinstance(uid,str) or not uid:warn('任务缺少编号','检查 Quests 列表');continue
            if uid in seen:warn('任务编号重复',uid);continue
            seen.add(uid)
            status=str(q.get('status'))
            if status in ('2','Started'):quests[2]+=1
            elif status in ('3','AvailableForFinish'):quests[3]+=1
            elif status in ('4','Success'):quests[4]+=1
        traders=obj(p.get('TradersInfo'))
        for tid,row in traders.items():
            ll=obj(row).get('loyaltyLevel')
            if ll is not None and not valid(ll):warn('忠诚等级异常',self.traders.get(tid,tid))
        opened=sum(obj(t).get('unlocked') is True and not obj(t).get('disabled') for t in traders.values())
        summary.append(f'任务   进行中 {quests[2]}   可交付 {quests[3]}   完成 {quests[4]}      商人已解锁 {opened}/{len(traders)}')
        counters=obj(obj(obj(p.get('Stats')).get('Eft')).get('OverallCounters'))
        stats={}
        for row in seq(counters.get('Items')):
            key=seq(obj(row).get('Key'))
            if len(key)==1 and key[0] in ('Sessions','Survived','Kills') and valid(row.get('Value')):
                stats[key[0]]=row['Value']
        runs=stats.get('Sessions')
        rate=f"{stats['Survived']/runs:.1%}" if runs and 'Survived' in stats else '—'
        summary.append(f"PMC 战局 {stats.get('Sessions','—')}    生存率 {rate}    击杀 {stats.get('Kills','—')}    TarCoin {p.get('TarCoinBalance','—')}")
        inv=obj(p.get('Inventory'))
        nodes,occupied={},{}
        sid=inv.get('stash')
        for i,row in enumerate(seq(inv.get('items'))):
            row=obj(row);uid=row.get('_id')
            if not isinstance(uid,str) or not uid:warn('物品缺少编号',f'Inventory.items[{i}]');continue
            if uid in nodes:warn('物品编号重复',uid);continue
            nodes[uid]=row
        if not sid or sid not in nodes:warn('主仓库记录缺失','检查 Inventory.stash')
        checked=set()
        for uid,row in nodes.items():
            parent=row.get('parentId')
            if parent and parent not in nodes:warn('找不到上级容器',uid+' → '+str(parent))
            path=set();cur=uid
            while cur in nodes and cur not in checked:
                if cur in path:warn('物品循环包含',cur);break
                path.add(cur);cur=nodes[cur].get('parentId')
            checked.update(path)
            tid=row.get('_tpl')
            if tid not in self.items:warn('缺少模板，请核对模组',f'{uid} · {tid}');continue
            props=obj(self.items[tid].get('_props'))
            qty=obj(row.get('upd')).get('StackObjectsCount',1)
            cap=props.get('StackMaxSize')
            if not valid(qty) or qty==0 or (valid(cap) and cap and qty>cap):
                warn('堆叠数量异常',f'{uid} · 数量 {qty}，上限 {cap}')
            if not sid or parent!=sid:continue
            loc=obj(row.get('location'))
            x,y=loc.get('x'),loc.get('y')
            w,h=props.get('Width'),props.get('Height')
            if loc.get('r') in (1,'Vertical'):w,h=h,w
            if not all(valid(v) for v in (x,y,w,h)) or not w or not h or row.get('slotId')!='hideout':
                warn('仓库位置或尺寸无效',uid);continue
            if x+w>getattr(self,'width',0) or y+h>getattr(self,'height',0) or w*h>10000:
                warn('疑似超出仓库边界',uid);continue
            collision=False
            for a in range(x,x+w):
                for b in range(y,y+h):
                    if occupied.setdefault((a,b),uid)!=uid:collision=True
            if collision:warn('基础占格可能重叠',uid+' · 请在游戏内核对折叠状态')
        if not getattr(self,'indexed',False):
            warn('未完成仓库索引','无法估值，请核对物品和模板数据')
            return dict(summary=summary,issues=problems,values=[])
        try:prices=obj(js(read(self.rt/DB/'templates/prices.json')))
        except (OSError,ValueError):prices={}
        totals=defaultdict(int)
        for row in self.stockRows:
            if valid(row['qty']) and row['qty']:totals[row['id']]+=row['qty']
        values=[]
        rub,usd,eur,gp=CURRENCY
        for tid,qty in totals.items():
            price=prices.get(tid);source='本地价格'
            if tid==rub:price,source=1,'面值'
            if not valid(price) or not price:price,source=self.book_prices.get(tid),'手册价'
            if not valid(price) or not price:price,source=0,'无报价'
            values.append(dict(id=tid,name=self.names.get(tid,tid),qty=qty,unit=price,amount=price*qty,
                               source=source,cat='现金' if tid in (rub,usd,eur) else '物品'))
        values.sort(key=lambda x:(-x['amount'],x['name']))
        for cat in ('物品','现金'):
            rows=[v for v in values if v['cat']==cat]
            summary.append(f"{cat}已知估值  ₽ {sum(v['amount'] for v in rows):,}     共 {len(rows)} 种 · 无报价 {sum(not v['unit'] for v in rows)} 种")
        return dict(summary=summary,issues=problems,values=values)

    def result(self):
        return dict(users=self.users,who=self.who,fp=self.fp,fields=sorted(self.fields.values(),key=lambda v:v['group']!='货币余额'),catalog=getattr(self,'catalog',[]),
            stock=self.stockRows,stash=self.stash,presets=self.presets)


def idle():
    import subprocess
    req(not (HOME.parent/'pending.json').exists(),'请先在模组管理器回退中断的模组操作。')
    # Use the same path and process checks as the launcher, including renamed executables.
    helper=HOME.parent/'SPT-ModManager.exe';guard(helper)
    req(subprocess.run([str(helper),'--idle'],creationflags=0x08000000,timeout=12).returncode==0,'请核对游戏安装，并正常退出本目录的游戏、服务端和启动器。')
    req(js(read(ROOT/CFG/'core.json')).get('compatibleTarkovVersion')=='1.3.5.1.48982','游戏版本不匹配。')
    verify_root()
def verify_root():
    guard(ROOT)
    cfg=js(read(HOME.parent/'game.json'))
    req(Path(cfg['game'])/'SPT_Runtime'==ROOT and cfg.get('build')=='5.0.0-48982','绑定目录已变化，请重新启动。')
    bound=os.environ.get('SPT_WORKSHOP_GAME')
    if bound:req(Path(bound)==ROOT.parent,'工坊和管理器的游戏路径不一致。')
    key=os.environ.get('SPT_WORKSHOP_KEY') or cfg.get('identity')
    pin=HOME.parent/'installation.id';guard(pin)
    if pin.is_file():req(js(read(pin))==key,'工具记录不属于当前安装。')
    if key:
        req(re.fullmatch('[0-9A-F]{48}',key) and cfg.get('identity',key)==key,'目录记录异常。')
        for i,path in enumerate([ROOT.parent,ROOT]):
            stat=path.stat()
            actual=f'{stat.st_dev & 0xffffffff:08X}{stat.st_ino & 0xffffffffffffffff:016X}'
            req(key[i*24:i*24+24]==actual,'游戏文件夹已被替换，请重新定位。')
def raid_report(rt,who):
    if not who:return dict(raidInfo='请先选择角色。',raids=[])
    req(profile(who),'角色标识无效')
    path=rt/'user/raid-reports'/who
    guard(path)
    if not path.exists():
        return dict(raidInfo='暂无同步战报。可在智能概览查看存档累计数据。',raids=[])
    req(path.stat().st_size<=16777216,'战报文件超过 16 MB。')
    def lower(row):
        return {k.lower():v for k,v in row.items()} if isinstance(row,dict) else {}
    doc=lower(js(read(path)))
    rows=doc.get('reports')
    req(isinstance(rows,list) and doc.get('schemaversion',2) in (1,2),'无法识别战报格式。')
    seen=set();raids=[]
    def amount(n):
        return type(n) in (int,float) and 0<=n<=10**16
    for row in map(lower,rows):
        rid=row.get('reportid')
        if str(row.get('profileid')).lower()!=who[:-5].lower() or not isinstance(rid,str) or not rid or rid in seen:continue
        end=row.get('endedat')
        if not amount(end) or end>=32503680000:continue
        side='Scav' if str(row.get('side')).lower() in ('scav','savage') else 'PMC' if str(row.get('side')).lower() in ('pmc','usec','bear') else '未知'
        loc=str(row.get('location') or '未知')[:60]
        status=str(row.get('exitstatus') or '—').upper()[:30]
        def val(k):
            v=row.get(k)
            return f'{v:,.0f}' if amount(v) else '—'
        a,b=row.get('broughtvalue'),row.get('lostvalue')
        net=a-b if amount(a) and amount(b) else None
        seen.add(rid)
        raids.append(dict(side=side,end=end,net=net,
            title=f"{time.strftime('%Y-%m-%d %H:%M',time.localtime(end))}    {side}    {MAPS.get(loc.lower(),loc)}    {status}    {str(row.get('exitname') or '')[:50]}",
            detail=f"击杀 {val('kills')}  爆头 {val('headshots')}  经验 {val('experience')}    带回 {val('broughtvalue')}  损失 {val('lostvalue')}  差额 "+('—' if net is None else f'{net:+,.0f} ₽')))
    raids.sort(key=lambda r:r['end'],reverse=True)
    return dict(raids=raids[:500],raidInfo=f'最近 {min(len(raids),500)} 局    跳过重复或无效记录 {len(rows)-len(raids)} 条')

def dispatch(o):
    global ROOT
    binding=js(read(HOME.parent/'game.json'))
    req(binding['build']=='5.0.0-48982','不匹配的安装版本。')
    ROOT=Path(binding['game'])/'SPT_Runtime'
    guard(ROOT)
    req(ROOT.is_absolute() and ROOT.drive.lower()==HOME.drive.lower() and not HOME.is_relative_to(ROOT.parent) and not ROOT.parent.is_relative_to(HOME.parent),'游戏与工坊需要同盘分开放置。')
    req(Path(__file__).resolve()==HOME/'src/studio.py','修改器路径发生变化。')
    verify_root()
    cmd=o['cmd'];who=o.get('who','')
    hist=History(ROOT,HOME,idle)
    req(not who or profile(who),'角色标识无效。')
    if cmd=='recover':
        hist.recover();return {}
    if cmd=='restore_database':
        hist.restore_database();return {}
    if cmd=='undo':
        side=o['side'];req(side=='rules' or (side==who and profile(who)),'还原目标无效。')
        hist.undo(side,o['whole']);return {}
    if cmd=='load' and hist.pending.exists():return {'pending':True}
    req(not hist.pending.exists(),'存在中断操作，请先回退。')
    if cmd=='reports':
        result=raid_report(ROOT,who)
        result['raidKey']=sha(enc(result).encode())
        return result
    s=Studio(ROOT,who)
    if cmd=='load':
        if TC_KEY in s.fields:
            s.fields[TC_KEY]['original']=hist.original_tc(s.who,s.raw[s.profile])
        result=s.result()
        result['runtime']=RULEFILE in s.docs and 'items' in s.docs[RULEFILE] and getattr(s,'indexed',False)
        result['progressNotes']=getattr(s,'progressNotes',[])
        result['passCost']=getattr(s,'passCost',-1)
        if getattr(s,'indexed',False):
            try:result.update(tiles=s.layout(),cols=s.width,lines=s.height)
            except (KeyError,ValueError,TypeError,AttributeError):s.notices.append('无法核对仓库布局。')
            try:result['tasks']=s.tasks()
            except (KeyError,ValueError,TypeError,AttributeError):s.notices.append('无法完整读取任务表。')
            try:result['materials']=s.materials()
            except (ValueError,TypeError,KeyError,AttributeError,OverflowError):
                s.notices.append('材料需求无法完整读取，已停用补齐。')
        try:result['overview']=s.overview()
        except (ValueError,TypeError,KeyError,AttributeError,OverflowError):
            s.notices.append('概览读取不完整，请核对角色和本地模板。')
        result['history']=hist.report(s.who)
        result['databaseFiles']=sorted(hist.database_files)
        if hist.database_files:
            s.notices.insert(0,'旧版曾修改受校验的数据库。请在「历史与还原」选择「仅还原数据库」后再启动服务端。')
        if hist.damaged:s.notices.append(f'检测到 {hist.damaged} 个异常批次，已跳过显示。请检查 Tuner/history。')
        result['warning']=' '.join(s.notices[:3])
        return result
    if cmd=='template':
        req(s.fp==o['fp'],'物品配置已变化，请重读。')
        return dict(fields=s.template_fields(o['id']))
    req(cmd in ('preview','apply'),'操作无效。')
    req(s.fp==o['fp'],'游戏文件已在外部发生变化。请重读数据后再修改。')
    plans,view=s.prepare(o.get('values',{}),o.get('cart',[]),o.get('remove'),o.get('mail'),o.get('task'))
    request=[s.who,s.fp,o.get('values',{}),o.get('cart',[]),o.get('remove'),o.get('mail'),o.get('task')]
    digest=sha(enc([view,request]).encode())
    if cmd=='apply':
        req(o.get('digest')==digest,'预览内容发生变化，已取消。')
        hist.commit(plans,s.titles)
    view['digest']=digest
    return view
if __name__=='__main__':
    try:print(enc(dispatch(js(sys.stdin.buffer.read()))))
    except Exception as err:print(enc(dict(error=str(err)or type(err).__name__)))
