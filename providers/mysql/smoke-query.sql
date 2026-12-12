SELECT CONCAT_WS(':',
    (SELECT COUNT(*) FROM movies),
    (SELECT COUNT(*) FROM actors),
    (SELECT COUNT(*) FROM movie_actors)
) AS movies_actors_links;
