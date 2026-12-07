# HabitatDetail A layout: room-local metres (x right, z north, y up; floor y=0).
# Shell spring is 4.26 m in H01-H04 (ColonyShell.Dome: max(3.68, crown(3.2)+.62)), so 4.2 m walls stay under the vault.
HEIGHT = 4.2
THICK = 0.24

# wall: (name, (ax, az), (bx, bz), [openings], label)
# opening: (s0, s1, sill, head, kind)  s = metres from a toward b; kind open|door|hatch
# label: (s_center, side, text) side +1 faces normal (dz, -dx) = up x dir, -1 the opposite face
WALLS = {
 'H01': [
  ('Processing front', (-7.0, 2.8), (7.0, 2.8), [(1.1, 5.05, 0, 3.0, 'open'), (7.4, 13.2, 0, 3.0, 'open')],
   (3.0, 1, 'INTAKE PROCESSING')),
  ('Processing west return', (-7.0, 2.8), (-7.0, 7.98), [], None),
  ('Processing east return', (7.0, 2.8), (7.0, 7.98), [], None),
  ('Property hold front', (-10.82, -4.75), (-2.1, -4.75), [(4.2, 6.0, 0, 2.4, 'door')], (5.1, -1, 'PROPERTY HOLD')),
  ('Property hold side', (-2.1, -4.75), (-2.1, -7.98), [], None),
  ('Search room front', (5.8, -2.9), (10.82, -2.9), [(0.4, 2.0, 0, 2.4, 'door')], (1.2, -1, 'SEARCH ROOM')),
  ('Search room side', (5.8, -2.9), (5.8, -7.98), [], None),
 ],
 'H02': [
  ('Return corridor wall', (-14.2, -13.7), (-14.2, 13.7),
   [(8.1, 10.8, 0, 3.2, 'open'), (14.2, 16.6, 0.95, 2.1, 'hatch'), (23.1, 25.3, 0, 2.5, 'door')],
   (15.4, 1, 'TRAY RETURN')),
 ],
 'H03': [
  ('Ward A partition', (2.7, -11.1), (2.7, 0.6), [(6.7, 11.1, 0, 3.4, 'open')], (8.9, -1, 'WARD A')),
  ('Ward A jog', (2.7, 0.6), (1.6, 0.6), [], None),
  ('Ward A north partition', (1.6, 0.6), (1.6, 11.1), [(1.6, 3.6, 0, 2.5, 'door')], None),
  ('Wash anteroom wall', (-13.5, -10.45), (-13.5, 10.45), [(10.85, 15.45, 0, 3.4, 'open')], (13.15, 1, 'WASH ANTEROOM')),
 ],
 'H04': [
  ('Ward spine wall', (-1.2, -10.55), (-1.2, 10.55), [(8.35, 12.15, 0, 3.4, 'open'), (14.95, 18.95, 0, 3.4, 'open')],
   (10.25, 1, 'WARD WEST')),
  ('Linen store front', (-18.3, -5.6), (-11.6, -5.6), [(2.0, 3.8, 0, 2.4, 'door')], (2.9, -1, 'LINEN STORE')),
  ('Linen store side', (-11.6, -5.6), (-11.6, -10.2), [], None),
  ('Sluice front', (11.4, -4.6), (18.8, -4.6), [(0.8, 2.4, 0, 2.4, 'door')], (1.6, -1, 'SLUICE')),
  ('Sluice side', (11.4, -4.6), (11.4, -10.2), [], None),
 ],
}
