"""Regression tests for SPT database integrity and legacy workshop undo."""
import json
from pathlib import Path
import sys
import tempfile
import unittest
import uuid

sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'src/editor'))
from studio import CFG, CONFIGS, DB, G, PRO, History, Studio, js, make_patch, mp, read, sha, store, transform

PMC=CFG+'pmc.json'
MAP=mp('woods')
WHO='a'*24+'.json'

class DatabaseTests(unittest.TestCase):
    def setUp(self):
        tmp=tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.rt=Path(tmp.name)
        self.h=History(self.rt,self.rt,lambda:None)
        for key in CONFIGS:
            self.write(CFG+key+'.json',{})
        self.write(CFG+'insurance.json',dict(returnChancePercent={}))
        self.write(CFG+'trader.json',dict(updateTime=[]))
        self.write(CFG+'quest.json',dict(repeatableQuests=[]))
        self.write(CFG+'bot.json',dict(maxBotCap=dict(default=18,woods=23)))
        self.write(PMC,dict(useDifficultyOverride=False,difficulty='AsOnline',
                            looseWeaponInBackpackChancePercent=1,weaponHasEnhancementChancePercent=2))
        self.write(G,dict(config=dict(MaxBotsAliveOnMap=20,MaxBotsAliveOnMapPvE=21,
            exp=dict(level=dict(exp_table=[dict(exp=0)])))))
        self.write(MAP,dict(BotMax=18,EscapeTimeLimit=40))
        self.write(PRO+WHO,dict(test=0))
        self.before=self.disk()

    def write(self,name,data):
        path=self.rt/name
        path.parent.mkdir(exist_ok=True,parents=True)
        path.write_bytes(json.dumps(data,indent=2).replace('\n','\r\n').encode('utf-8-sig'))

    def disk(self):
        return {f:read(self.rt/f) for f in (G,MAP,PMC,PRO+WHO)}

    def legacy(self,edits):
        # Generate the exact pre-1.5.1 history format, including mixed batches.
        ident=uuid.uuid4().hex
        plans={}
        for name,ops in edits.items():
            raw=read(self.rt/name)
            delta=make_patch(raw,ops)
            plans[name]=dict(a=sha(raw),b=sha(transform(raw,delta)),steps=[delta],undo=False)
        index=self.h.index()
        for side in {self.h.side(f) for f in plans}:index.setdefault(side,[]).append(ident)
        self.h.plan(index,plans,[dict(id=ident,files=plans,when='2026-12-24',titles={})])

    def test_screenshot_and_independent_restore(self):
        self.legacy({G:{('config','MaxBotsAliveOnMap'):35,('config','MaxBotsAliveOnMapPvE'):32},
                     PMC:{('looseWeaponInBackpackChancePercent',):30,('weaponHasEnhancementChancePercent',):40,
                          ('useDifficultyOverride',):True,('difficulty',):'Easy'}})
        changed=self.disk()
        self.assertNotEqual(changed[G],self.before[G])
        self.h.report('')
        self.assertEqual(self.h.database_files,{G})
        self.h.restore_database()
        self.assertEqual(self.disk(),dict(changed,**{G:self.before[G]}))
        self.assertEqual(self.h.report('')[0]['files'],1)
        self.assertFalse(self.h.database_files)
        self.h.undo('rules')
        self.assertEqual(self.disk(),self.before)

    def test_multistep_and_profile(self):
        self.legacy({G:{('config','MaxBotsAliveOnMap'):28},PRO+WHO:{('test',):1}})
        self.legacy({PMC:{('difficulty',):'Easy'}})
        self.legacy({G:{('config','MaxBotsAliveOnMap'):40},MAP:{('BotMax',):24},PMC:{('difficulty',):'Hard'}})
        self.h.restore_database()
        self.assertEqual(read(self.rt/G),self.before[G])
        self.assertEqual(read(self.rt/MAP),self.before[MAP])
        self.assertEqual(js(read(self.rt/(PRO+WHO)))['test'],1)
        self.h.undo('rules')
        self.assertEqual(js(read(self.rt/PMC))['difficulty'],'Easy')
        self.h.undo('rules')
        self.h.undo(WHO)
        self.assertEqual(self.disk(),self.before)

    def test_external_conflict(self):
        self.legacy({G:{('config','MaxBotsAliveOnMap'):28},MAP:{('BotMax',):24}})
        self.write(MAP,dict(external=True))
        before=self.disk(),self.h.index()
        with self.assertRaises(ValueError):self.h.restore_database()
        self.assertEqual((self.disk(),self.h.index()),before)

    def test_interruption(self):
        self.legacy({G:{('config','MaxBotsAliveOnMap'):28},MAP:{('BotMax',):24},PMC:{('difficulty',):'Easy'}})
        before=self.disk(),self.h.index()
        def interrupt():
            if read(self.rt/G)==self.before[G]:
                self.h.idle=lambda:None
                raise ValueError('test interrupt')
        self.h.idle=interrupt
        with self.assertRaises(ValueError):self.h.restore_database()
        self.assertEqual((self.disk(),self.h.index()),before)
        self.assertFalse(self.h.pending.exists())

    def test_protection_and_bot_config(self):
        s=Studio(self.rt)
        self.assertFalse(any(f.startswith(DB) for f,_ in s.links.values()))
        for key in ('globals/config.MaxBotsAliveOnMap','globals/config.MaxBotsAliveOnMapPvE','woods/BotMax'):
            with self.assertRaises(ValueError):s.prepare({key:'30'},[])
        for name in (G,MAP):
            with self.assertRaises(ValueError):self.h.commit({name:{}},{})
        plans,_=s.prepare({'bot/maxBotCap.woods':'31','pmc/difficulty':'Easy'},[])
        self.assertEqual(set(plans),{CFG+'bot.json',PMC})
        self.h.commit(plans,s.titles)
        self.assertEqual(read(self.rt/G),self.before[G])
        self.assertEqual(read(self.rt/MAP),self.before[MAP])
        self.assertEqual(js(read(self.rt/CFG/'bot.json'))['maxBotCap']['woods'],31)
        with self.assertRaises(ValueError):self.h.restore_database()

if __name__=='__main__':unittest.main()
