"""Adds the app's own translations to the menu entry's actions: action-names.py <entry> <Strings folder> <output>"""
import glob, os, re, sys
entry, strings, output = sys.argv[1:]
KEYS = {'QuickNote': 'Str_Quick_Title', 'NewNote': 'Str_KS_NewNote', 'Today': 'Str_Ctx_TodayNote', 'Search': 'Str_KS_Search', 'Exit': 'Str_Tray_Exit'}

def locale(name):
    """The name a desktop looks for: pt_BR and zh_TW keep their country, the rest are the language alone."""
    language, _, country = name.partition('-')
    return language + '_' + country if language in ('pt', 'zh') else language

def said(text, key):
    found = re.search(r'x:Key="%s"[^>]*>([^<]+)<' % key, text)
    return found and found[1].replace('&#8203;', '').strip()   # Thai's marks for line breaks

languages = {locale(os.path.basename(f)[:-5]): open(f, encoding='utf-8').read() for f in glob.glob(os.path.join(strings, '*.xaml'))}
english = languages.pop('en')
lines, action = [], None
for line in open(entry, encoding='utf-8').read().splitlines():
    group = re.match(r'\[(?:Desktop Action (\w+))?', line)
    if group: action = group[1]
    lines.append(line)
    if action and line.startswith('Name='):
        if line[5:] != said(english, KEYS[action]): sys.exit('The entry and the app disagree on ' + action)
        for language in sorted(languages):
            name = said(languages[language], KEYS[action])
            if not name: sys.exit('%s has no name for %s' % (language, action))
            lines.append('Name[%s]=%s' % (language, name))
with open(output, 'w', encoding='utf-8', newline='\n') as f: f.write('\n'.join(lines) + '\n')
