"""Read-only season templates and character isolation."""
import unittest
import test_currency as fixture
from studio import DB,G,store,js,History,transform

SC='p/characters.scav.'
PMC='p/characters.pmc.'
DOC=PMC+'BattlePassUniversalDocumentBalance'
LIMIT=PMC+'battlePassDocumentLimitData.s1.remainingLimit'
PVE=PMC+'Info.PrestigeLevels.pve'

class Progression(unittest.TestCase):
    def setUp(self):
        fixture.CurrencyTest.setUp(self)
        self.db=self.rt/DB
        self.pmc.update(BattlePassUniversalDocumentBalance=8,
            BattlePassProgress={'s1':dict(obtainedRewardIds=['a'],completed=False)},
            battlePassDocumentLimitData={'s1':dict(totalLimit=50,remainingLimit=4,refreshTime=987)})
        self.pmc['Info'].update(Experience=0,PrestigeLevels=dict(regular=1,pve=0),
            SelectedPrestigeGameMode='regular',PrestigeGameMode='regular',PrestigeLevel=1)
        self.scav=dict(Info=dict(Level=1,Experience=1,Nickname='Test'),Health=dict(Energy=dict(Current=9,Maximum=60)))
        store(self.rt/G,dict(config=dict(exp=dict(level=dict(exp_table=[dict(exp=0),dict(exp=100),dict(exp=200)])))))
        (self.db/'season').mkdir()
        self.passes=self.db/'season/battlePass.json'
        store(self.passes,dict(battlePasses=[dict(id='s1',pages=[dict(rewards=[dict(id='a',cost=5),dict(id='b',cost=25)])])]))
        self.levels=self.db/'templates/prestige.json'
        store(self.levels,dict(elements=[dict(id='one'),dict(id='two')]))
    def load(self):
        store(self.file,dict(characters=dict(pmc=self.pmc,scav=self.scav)))
        return fixture.Fixture(self.rt)
    def preview(self,s,values):
        before=self.file.read_bytes()
        plan,_=s.prepare(values,[])
        self.assertEqual(before,self.file.read_bytes())
        return js(transform(before,plan[s.profile]['steps'][0]))['characters']
    def test_pass(self):
        s=self.load()
        self.assertEqual(s.passCost,25)
        p=self.preview(s,{DOC:'25',LIMIT:'50'})['pmc']
        self.assertEqual(p['battlePassDocumentLimitData']['s1'],dict(totalLimit=50,remainingLimit=50,refreshTime=987))
        self.assertEqual(p['BattlePassProgress'],self.pmc['BattlePassProgress'])
        self.assertEqual(p['BattlePassUniversalDocumentBalance'],25)
        for k,x in [(LIMIT,'51'),(DOC,'-1'),(PVE,'3')]:
            with self.assertRaises(ValueError):s.prepare({k:x},[])
    def test_unknown_pass(self):
        self.pmc['BattlePassProgress']['s1']['obtainedRewardIds']=['z']
        self.assertFalse(hasattr(self.load(),'passCost'))
    def test_prestige(self):
        s=self.load();raw=self.file.read_bytes()
        plans,view=s.prepare({PVE:'2'},[])
        self.assertEqual(len(view['changes']),5)
        h=History(self.rt,self.rt,lambda:None)
        h.commit(plans,s.titles)
        info=js(self.file.read_bytes())['characters']['pmc']['Info']
        self.assertEqual(info['PrestigeLevels'],dict(regular=0,pve=2))
        self.assertEqual(info['PrestigeLevel'],2)
        self.assertEqual(info['SelectedPrestigeGameMode'],'pve')
        h.undo(s.who,False)
        self.assertEqual(self.file.read_bytes(),raw)
    def test_stale_or_missing_templates(self):
        s=self.load();self.levels.unlink()
        t=self.load()
        self.assertNotEqual(s.fp,t.fp)
        self.assertNotIn(PVE,t.fields)
        self.assertIn(DOC,t.fields)
    def test_scav(self):
        s=self.load()
        x=self.preview(s,{SC+'Info.Nickname':'测试玩家',SC+'Info.Level':'3',SC+'Health.Energy.Current':'60'})
        self.assertEqual(x['pmc'],self.pmc)
        self.assertEqual(x['scav']['Info'],dict(Level=3,Experience=300,Nickname='测试玩家'))
        x=self.preview(s,{SC+'Info.Experience':'120'})
        self.assertEqual(x['scav']['Info']['Level'],2)
        for edits in [{SC+'Info.Level':'2',SC+'Info.Experience':'120'},{SC+'Info.Nickname':'a\nb'},{SC+'Health.Energy.Current':'61'}]:
            with self.assertRaises(ValueError):s.prepare(edits,[])
    def test_missing_scav(self):
        self.scav=None
        s=self.load()
        self.assertFalse(any(k.startswith(SC) for k in s.fields))
        self.assertIn(PVE,s.fields)
if __name__=='__main__':unittest.main()
