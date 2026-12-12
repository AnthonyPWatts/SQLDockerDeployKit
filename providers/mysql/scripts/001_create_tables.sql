CREATE TABLE movies (
    id int AUTO_INCREMENT PRIMARY KEY,
    title varchar(100) NOT NULL,
    release_year int NOT NULL,
    genre varchar(50),
    director varchar(100),
    CONSTRAINT uq_movies_title_release_year UNIQUE (title, release_year)
);

CREATE TABLE actors (
    id int AUTO_INCREMENT PRIMARY KEY,
    name varchar(100) NOT NULL,
    birth_date date,
    CONSTRAINT uq_actors_name UNIQUE (name)
);

CREATE TABLE movie_actors (
    movie_id int NOT NULL,
    actor_id int NOT NULL,
    PRIMARY KEY (movie_id, actor_id),
    FOREIGN KEY (movie_id) REFERENCES movies(id) ON DELETE CASCADE,
    FOREIGN KEY (actor_id) REFERENCES actors(id) ON DELETE CASCADE
);
