-- Lists the program needs. Only missing rows are added.

INSERT dbo.Setting (SettingId, Name, HelpText, IsRequired)
SELECT v.* FROM (VALUES
    (1, N'Web address', N'The address their users will visit', 1),
    (2, N'Sign-in method', N'Password, or the client''s own single sign-on', 1),
    (3, N'Main contact', N'Who to call about a serious problem, with a phone number', 1),
    (4, N'User import', N'Where the user list comes from and how often', 1),
    (5, N'Data retention', N'How long records are kept', 1),
    (6, N'Branding', N'Logo and colours, if different from standard', 0),
    (7, N'Special arrangements', N'Anything unusual that support should know', 0)
) v (SettingId, Name, HelpText, IsRequired)
WHERE NOT EXISTS (SELECT 1 FROM dbo.Setting s WHERE s.SettingId = v.SettingId);
GO

-- Bank holidays in England and Wales. Add each new year when it is announced.
INSERT dbo.BankHoliday (HolidayOn)
SELECT v.HolidayOn FROM (VALUES
    (CONVERT(DATE, '20260101')), ('20260403'), ('20260406'), ('20260504'), ('20260525'), ('20260831'), ('20261225'), ('20261228'),
    ('20270101'), ('20270326'), ('20270329'), ('20270503'), ('20270531'), ('20270830'), ('20271227'), ('20271228')
) v (HolidayOn)
WHERE NOT EXISTS (SELECT 1 FROM dbo.BankHoliday b WHERE b.HolidayOn = v.HolidayOn);
GO
