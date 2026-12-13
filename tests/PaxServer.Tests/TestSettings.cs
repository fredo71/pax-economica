// one test at a time: the notices all go to one file (NoticeLog), and a test reading it must see only its own
[assembly: CollectionBehavior(DisableTestParallelization = true)]
