import unittest,tempfile
from pathlib import Path
import test_currency
from studio import raid_report,store
class Reports(unittest.TestCase):
    def test_read(self):
        with tempfile.TemporaryDirectory() as t:
            rt=Path(t)
            who='a'*24+'.json'
            self.assertFalse(raid_report(rt,who)['raids'])
            p=rt/'user/raid-reports'/who
            p.parent.mkdir(parents=True)
            row=dict(ProfileId=who[:-5],ReportId='1',EndedAt=1777777777,Location='woods',BroughtValue=0,LostValue=30)
            store(p,dict(Reports=[row,row,dict(row,ProfileId='b'*24,ReportId='2'),dict(reportId='3',profileId=who[:-5],side='scav',endedAt=1800000000)]))
            a,b=raid_report(rt,who)['raids']
            self.assertEqual(a['side'],'Scav')
            self.assertIsNone(a['net'])
            self.assertIn('森林',b['title'])
            self.assertEqual(b['net'],-30)
            self.assertEqual(b['side'],'未知')
            store(p,dict(Reports=[dict(row,ProfileId=who[:-5].upper(),Side='Pmc')]))
            self.assertEqual(raid_report(rt,who)['raids'][0]['side'],'PMC')
            with self.assertRaises(ValueError):raid_report(rt,'../bad.json')
if __name__=='__main__':unittest.main()
