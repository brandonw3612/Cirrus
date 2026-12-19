delete
from PlaylistsCache
where Id in (select value from json_each($idsJson));