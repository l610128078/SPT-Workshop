import unittest
import test_database as db
from studio import CFG,Studio,js,read
class Waves(unittest.TestCase):
    write=db.DatabaseTests.write
    disk=db.DatabaseTests.disk
    def setUp(self):
        db.DatabaseTests.setUp(self)
        self.write(db.MAP,dict(EscapeTimeLimit=10,waves=[dict(WildSpawnType='assault',SpawnPoints='village',number=5)],
            BossLocationSpawn=[dict(BossName='bossTest',BossZone='forest',BossEscortAmount='3')]))
        self.write(CFG+'location.json',dict(customWaves=dict(normal={},boss={}),addCustomBotWavesToMaps=True))
    def test_wave(self):
        s=Studio(self.rt)
        original=read(self.rt/db.MAP)
        p,_=s.prepare({'location/customWaves.normal.woods.plan.count':'2','location/customWaves.boss.woods.plan.name':'bossTest'},[])
        self.h.commit(p,s.titles)
        result=js(read(self.rt/CFG/'location.json'))['customWaves']
        self.assertEqual(result['normal']['woods'][1]['time_max'],150)
        self.assertEqual(result['boss']['woods'][0]['BossZone'],'forest')
        self.assertEqual(original,read(self.rt/db.MAP))
        with self.assertRaisesRegex(ValueError,'重复'):Studio(self.rt).prepare({'location/customWaves.normal.woods.plan.count':'2'},[])
        self.h.undo('rules',False)
        self.assertFalse(js(read(self.rt/CFG/'location.json'))['customWaves']['boss'])
    def test_reject(self):
        with self.assertRaisesRegex(ValueError,'时长'):Studio(self.rt).prepare({'location/customWaves.normal.woods.plan.count':'10'},[])
if __name__=='__main__':unittest.main()
