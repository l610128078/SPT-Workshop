"""Offline tasks and atomic reward synchronization."""
import unittest
import test_currency as base
from studio import DB, G, History, store, js, transform

class Tasks(unittest.TestCase):
    load=base.CurrencyTest.load
    def setUp(self):
        base.CurrencyTest.setUp(self)
        self.pmc.update(Quests=[dict(qid='a',status=2,statusTimers={'2':10})],
                        TradersInfo=dict(t=dict(standing=0.05,unlocked=False)),
                        Skills=dict(Common=[dict(Id='Attention',Progress=90)]))
        self.pmc['Info']['Experience']=10
        store(self.rt/G,dict(config=dict(exp=dict(level=dict(exp_table=[dict(exp=0),dict(exp=100)])))))
        self.path=self.rt/DB/'templates/quests.json'
        self.sync=dict(id='a',code=4,sync=True)
        self.reward=[dict(type='Experience',value=95),dict(type='TraderStanding',target='t',value=0.1),
                     dict(type='Skill',target='Attention',value=20),dict(type='TraderUnlock',target='t'),
                     dict(type='Item',items=[dict(_id='x',_tpl=base.RUB,upd=dict(StackObjectsCount=130))],value=130)]
    def read(self):
        store(self.path,dict(a=dict(QuestName='Alpha',rewards=dict(Success=self.reward)),
            b=dict(conditions=dict(AvailableForStart=[dict(conditionType='Quest',target='a',status=[4])]))))
        return self.load()
    def test_graph(self):
        a,b=self.read().tasks()
        self.assertEqual((a['children'],b['parents'],b['code']),(['b'],['a'],-1))
    def test_rewards(self):
        s=self.read()
        old=self.file.read_bytes()
        plans,view=s.prepare({},[],task=self.sync)
        self.assertEqual(self.file.read_bytes(),old)
        self.assertEqual(view['stacks'],2)
        h=History(self.rt,self.rt,lambda:None)
        h.commit(plans,s.titles)
        m=base.Fixture(self.rt)
        p=m.pmc
        self.assertEqual(p['Quests'][0]['status'],4)
        self.assertIn('4',p['Quests'][0]['statusTimers'])
        self.assertEqual(p['Info']['Level'],2)
        self.assertEqual(p['Info']['Experience'],105)
        self.assertEqual(p['TradersInfo']['t'],dict(standing=.15,unlocked=True))
        self.assertEqual(p['Skills']['Common'][0]['Progress'],110)
        self.assertEqual([x['upd']['StackObjectsCount'] for x in p['Inventory']['items'][-2:]],[100,30])
        with self.assertRaises(ValueError):m.prepare({},[],task=self.sync)
        h.undo(s.who,False)
        self.assertEqual(self.file.read_bytes(),old)
    def test_state_only(self):
        self.pmc['Quests'][0].update(status='Started',statusTimers={'Started':1})
        s=self.read()
        plan,_=s.prepare({},[],task=dict(id='a',code=4))
        p=js(transform(self.file.read_bytes(),plan[s.profile]['steps'][0]))['characters']['pmc']
        self.assertEqual(p['Quests'][0]['status'],'Success')
        self.assertEqual(p['Inventory'],self.pmc['Inventory'])
        self.assertEqual(p['Info'],self.pmc['Info'])
    def test_duplicate(self):
        self.pmc['Quests'][0]['statusTimers']['4']=50
        with self.assertRaises(ValueError):self.read().prepare({},[],task=self.sync)
        self.pmc['Quests']*=2
        with self.assertRaises(ValueError):self.read().prepare({},[],task=self.sync)
    def test_partial_failure(self):
        self.reward.append(dict(type='Achievement'))
        s=self.read();raw=self.file.read_bytes()
        with self.assertRaisesRegex(ValueError,'游戏内处理'):s.prepare({},[],task=self.sync)
        self.assertEqual(self.file.read_bytes(),raw)
    def test_space(self):
        s=self.read();s.start=s.height
        with self.assertRaisesRegex(ValueError,'空格不足'):s.prepare({},[],task=self.sync)
    def test_mixed_and_stale(self):
        s=self.read()
        with self.assertRaises(ValueError):s.prepare({},[dict(id=base.RUB,qty=2)],task=self.sync)
        self.reward[0]['value']=100
        self.assertNotEqual(s.fp,self.read().fp)
if __name__=='__main__':unittest.main()
