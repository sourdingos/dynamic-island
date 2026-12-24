"""The film about what came after it, in own.6, own.7 and own.8: its words, its scenes, what sounds in it (words.py, cut.py)."""
MID, LEFT = 'mid', 'left'
LOOKS = 'Пять игровых оформлений'
WORDS = {
    'intro': (MID, 'Что нового на острове', 'сборки own.6, own.7 и own.8'),
    'games': (LEFT, 'Игры на\u00a0одной\u00a0полке', 'Остров сам узнаёт игру из любого магазина и считает время'),
    'stats': (LEFT, 'Статистика за любой срок', 'Неделя, месяц, год или свои даты. Сохраняется картинкой или таблицей'),
    'share': (LEFT, 'Поделиться картинкой', 'Всё, любимое или одна игра. Размер и фон на выбор'),
    'manga': (LEFT, 'Манга, манхва, маньхуа', 'Новые главы ищутся сразу на нескольких сайтах'),
    'racks': (LEFT, 'Шесть видов полки', 'Обложки, списки или колонки по состояниям'),
    'menu': (LEFT, 'Правый клик по обложке', 'Отметить главу или поменять состояние'),
    'notice': (LEFT, 'Одно уведомление на всё', 'Нажми, и развернётся список. Выключается там же'),
    'board': (LEFT, 'Главная собирается свободно', 'Плитка встаёт, куда поставишь, размер меняется за уголок'),
    'power': (MID, 'Питание в кружочках', 'Выключение, перезагрузка, сон и блокировка одним нажатием'),
    'arena': (LEFT, LOOKS, 'Волшебная арена'),
    'dungeon': (LEFT, LOOKS, 'Тёмное подземелье'),
    'tabletop': (LEFT, LOOKS, 'Настольная партия'),
    'rats': (LEFT, LOOKS, 'Крысиная семья'),
    'wood': (LEFT, LOOKS, 'Фэнтези-лес'),
    'heroes': (MID, 'Новые персонажи', 'Крыса, хомяк и кубик d20'),
    'noted': (LEFT, 'Заметки со списками', 'Галочки, дата и время, цвет, поиск'),
    'colour': (LEFT, 'Цвет острова и плашек', 'Меняется сразу, пока двигаешь полоску'),
    'pace': (LEFT, 'Плавнее и быстрее', 'Скорость, упругость и частота кадров на выбор'),
    'capture': (LEFT, 'Виден на скриншотах', 'Включается в основных настройках'),
    'finish': (MID, 'Всё это в own.8', 'своя сборка на открытом Atoll'),
}
SCENES = [('fun', 12.0), ('stats', 7.2), ('share', 6.0), ('manga', 9.6), ('menu', 4.8), ('notice', 4.8), ('board', 9.6), ('power', 4.8), ('themes', 10.8), ('noted', 6.0), ('colour', 6.0),
          ('pace', 7.2), ('capture', 3.6), ('finish', 3.6)]
# which words, in which scene, from and to which second of it (and, if not both, whether the title or the line)
SAID = [('fun', 'intro', 0.7, 3.25), ('fun', 'games', 4.5, 11.8), ('stats', 'stats', 0.3, 7.0), ('share', 'share', 0.3, 5.8), ('manga', 'manga', 0.3, 5.5), ('manga', 'racks', 5.95, 9.4),
        ('menu', 'menu', 0.3, 4.6), ('notice', 'notice', 0.3, 4.6), ('board', 'board', 0.3, 9.4), ('power', 'power', 0.5, 4.2),
        ('themes', 'arena', 0.3, 5.7, 'title'), ('themes', 'arena', 0.42, 0.98, 'line'), ('themes', 'dungeon', 1.2, 2.18, 'line'), ('themes', 'tabletop', 2.4, 3.38, 'line'), ('themes', 'rats', 3.6, 4.58, 'line'),
        ('themes', 'wood', 4.8, 5.7, 'line'), ('themes', 'heroes', 6.75, 10.6),
        ('noted', 'noted', 0.3, 5.8), ('colour', 'colour', 0.3, 5.8), ('pace', 'pace', 0.3, 7.0), ('capture', 'capture', 0.3, 3.4), ('finish', 'finish', 0.35, 9)]
LOWER = []
TAB = None
# the program's own sound for this notice
OWN_SOUND = ('manga.f32', 'notice', 0.5, 0.3, 0.45, 0.8)
START, END = ('fun', 3.6), ('finish', 0)
SWELLS = [('fun', 3.6), ('manga', 0), ('board', 0), ('themes', 0), ('finish', 0)]
QUIET = [(('notice', 0), ('board', 0)), (('noted', 0), ('colour', 0))]
FULL = [(('stats', 0), ('share', 0)), (('manga', 6), ('menu', 0)), (('board', 0), ('power', 0)), (('themes', 0), ('noted', 0)), (('pace', 0), ('finish', 0))]
# another tune for the same instruments: a bass note and five above it for each bar, what is plucked in a bar (sixteenth, which of the five, how loud), where the drum is
TUNE = dict(
    loop=[(38, [54, 57, 61, 64, 69]), (40, [56, 59, 64, 66, 71]), (37, [56, 59, 61, 64, 68]), (42, [57, 61, 64, 68, 73]),
          (38, [54, 57, 61, 64, 69]), (37, [57, 61, 64, 69, 71]), (40, [57, 59, 64, 66, 71]), (40, [56, 59, 64, 66, 71])],
    last=(33, [57, 61, 64, 69, 71]),
    plucked=[(0, 4, 1), (3, 2, .7), (6, 3, .86), (8, 1, .72), (11, 4, .7), (12, 2, .9), (14, 3, .66)],
    kicks=((0, 8, 11), (0, 6, 8)))
