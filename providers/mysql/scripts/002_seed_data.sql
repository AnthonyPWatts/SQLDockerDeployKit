INSERT INTO movies (id, title, release_year, genre, director)
VALUES
    (1, 'The Shawshank Redemption', 1994, 'Drama', 'Frank Darabont'),
    (2, 'The Godfather', 1972, 'Crime', 'Francis Ford Coppola'),
    (3, 'The Dark Knight', 2008, 'Action', 'Christopher Nolan'),
    (4, '12 Angry Men', 1957, 'Crime', 'Sidney Lumet'),
    (5, 'Schindler''s List', 1993, 'Biography', 'Steven Spielberg');

INSERT INTO actors (id, name, birth_date)
VALUES
    (1, 'Morgan Freeman', '1937-06-01'),
    (2, 'Al Pacino', '1940-04-25'),
    (3, 'Christian Bale', '1974-01-30'),
    (4, 'Henry Fonda', '1905-05-16'),
    (5, 'Liam Neeson', '1952-06-07');

INSERT INTO movie_actors (movie_id, actor_id)
VALUES (1, 1), (2, 2), (3, 3), (4, 4), (5, 5);
