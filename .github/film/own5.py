"""The film about 2.5.0-own.5: its words, its scenes, what sounds in it (words.py, cut.py)."""
MID, LEFT = 'mid', 'left'
WORDS = {
    'intro': (MID, 'Остров для Windows', 'своя сборка 2.5.0-own.5'),
    'home': (LEFT, 'Главная из своих виджетов', 'Добавь, поменяй размер, перетащи. Всё прямо на ней'),
    'tabs': (LEFT, 'Вкладки листает Tab', 'Музыка, погода, таймер, буфер, заметки, календарь, итоги дня, система'),
    'sides': (MID, 'Кружки по бокам', 'До пяти с каждой стороны. Клик выключает микрофон, колёсико меняет громкость'),
    'like': (MID, 'Лайк для Яндекс Музыки', 'Сердечко появляется справа, плеер открывать не нужно'),
    'files': (MID, 'Файл скачался', 'Полоска показывает, сколько карточка ещё повисит. Клик откроет папку с файлом'),
    'timer': (LEFT, 'Таймер до секунды', 'Время крутится колёсиком мыши'),
    'counts': (MID, 'Отсчёт виден на капсуле', 'в ролике он ускорен'),
    'rings': (MID, 'И его слышно', 'У таймера, напоминаний и уведомлений свои звуки, любой можно выключить'),
    'reminder': (LEFT, 'Удобные напоминания', 'Впиши дело, а день и время выбери мышкой'),
    'behind': (LEFT, '12 живых фонов', 'Северное сияние, неоновый закат, океан, космос'),
    'decor': (MID, '15 украшений', 'Неон, сакура, фонарики, листья: не только на Новый год'),
    'ghost': (MID, 'Не мешает работать', 'Под курсором капсула прозрачна, клики проходят сквозь неё'),
    'opens': (LEFT, 'Открывается двойным кликом', 'или своей клавишей'),
    'end': (MID, 'Всё можно менять под себя', 'своя сборка на открытом Atoll'),
}
SCENES = [('home', 10.8), ('tabs', 7.2), ('sides', 6.0), ('like', 4.8), ('files', 4.8), ('timer', 9.6), ('reminder', 6.0), ('looks', 10.8), ('ghost', 7.2), ('end', 3.6)]
# which words, in which scene, from and to which second of it
SAID = [('home', 'intro', 0.7, 3.25), ('home', 'home', 4.5, 10.6), ('tabs', 'tabs', 0.25, 6.2), ('sides', 'sides', 0.5, 5.8), ('like', 'like', 0.45, 4.6),
        ('files', 'files', 0.45, 4.6), ('timer', 'timer', 1.0, 3.55), ('timer', 'counts', 4.3, 6.3), ('timer', 'rings', 6.75, 9.35), ('reminder', 'reminder', 0.3, 5.8),
        ('looks', 'behind', 0.3, 4.4), ('looks', 'decor', 5.3, 10.55), ('ghost', 'ghost', 0.35, 4.0), ('ghost', 'opens', 4.75, 6.95), ('end', 'end', 0.35, 9)]
LOWER = ['ghost']   # there is a program's window over the usual place
TAB = 'tabs', [round(0.6 * i, 2) for i in range(1, 9)]   # these words have the Tab key under them; it is pressed at these seconds of the scene
# a sound of the program's own: its file, the scene, the second, how loud, how quiet the music is meanwhile and for how long
OWN_SOUND = ('timer.f32', 'timer', 6.6, 0.42, 0.3, 1.7)
# the music: where the drums come in, where the last chord is, what is led up to, where it is quiet, where there is more of it
START, END = ('home', 3.6), ('end', 0)
SWELLS = [('home', 3.6), ('looks', 0), ('end', 0)]
QUIET = [(('timer', 4.6), ('reminder', 0))]
FULL = [(('tabs', 0), ('sides', 0)), (('looks', 0), ('ghost', 0))]
TUNE = {}   # music.py's own
